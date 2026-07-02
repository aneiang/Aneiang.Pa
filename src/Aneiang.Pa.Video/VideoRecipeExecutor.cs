using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Aneiang.Pa.Abstractions.Video;

namespace Aneiang.Pa.Video;

/// <summary>视频 Recipe 执行引擎</summary>
internal sealed class VideoRecipeExecutor
{
    private readonly HttpClient _http;
    private static readonly Regex TemplateRegex = new(@"\{(\w+)\}", RegexOptions.Compiled);

    public VideoRecipeExecutor()
    {
        var handler = new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        };
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(10) };
    }

    /// <summary>先获取信息不下载</summary>
    public async Task<VideoInfo> GetInfoAsync(
        VideoRecipe recipe,
        IDictionary<string, object?> variables,
        CancellationToken ct)
    {
        return await ExecuteInfoAsync(recipe, variables, ct);
    }

    /// <summary>完整执行：获取信息 → 获取流 → 下载</summary>
    public async Task<VideoDownloadResult> DownloadAsync(
        VideoRecipe recipe,
        IDictionary<string, object?> variables,
        VideoDownloadOptions options,
        IProgress<VideoDownloadProgress>? progress,
        CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();

        // Step 1 + 2: 获取视频元信息
        var info = await ExecuteInfoAsync(recipe, variables, ct);

        // Step 3 + 4: 获取下载地址并下载
        return await ExecuteDownloadAsync(recipe, info, variables, options, progress, sw, ct);
    }

    private async Task<VideoInfo> ExecuteInfoAsync(
        VideoRecipe recipe,
        IDictionary<string, object?> variables,
        CancellationToken ct)
    {
        // Step 1: 获取视频信息
        var infoUrl = RenderTemplate(recipe.InfoFetch.Url, variables);
        var infoReq = new HttpRequestMessage(
            recipe.InfoFetch.Method.Equals("POST", StringComparison.OrdinalIgnoreCase)
                ? HttpMethod.Post : HttpMethod.Get, infoUrl);

        foreach (var h in recipe.InfoFetch.Headers)
            infoReq.Headers.TryAddWithoutValidation(h.Key, RenderTemplate(h.Value, variables));

        var infoResp = await _http.SendAsync(infoReq, ct);
        infoResp.EnsureSuccessStatusCode();
        var infoJson = await infoResp.Content.ReadAsStringAsync();
        infoJson = UnwrapJsonP(infoJson);

        // Step 2: 用 JSONPath 提取字段
        using var infoDoc = JsonDocument.Parse(infoJson);
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var kv in recipe.InfoFields)
        {
            var value = JsonPathGet(infoDoc.RootElement, kv.Value);
            if (value != null)
                fields[kv.Key] = value;
        }

        // 如果有 stream 配置，获取下载地址
        string? downloadUrl = null;
        if (recipe.Stream != null)
        {
            if (!string.IsNullOrEmpty(recipe.Stream.DownloadUrlTemplate) && string.IsNullOrEmpty(recipe.Stream.Url))
            {
                // 模式 A: download_url_template → 从 info 字段直接拼接（腾讯视频等单步 API）
                var templateVars = new Dictionary<string, object?>();
                foreach (var kv in fields) templateVars[kv.Key] = kv.Value;
                downloadUrl = RenderTemplate(recipe.Stream.DownloadUrlTemplate, templateVars);
            }
            else if (!string.IsNullOrEmpty(recipe.Stream.Url))
            {
                // 模式 B: 二次 API 调用 → 提取 download_url（B站等两步 API）
                var streamVars = new Dictionary<string, object?>(variables);
                foreach (var kv in fields) streamVars[kv.Key] = kv.Value;
                var streamUrl = RenderTemplate(recipe.Stream.Url, streamVars);
                var streamReq = new HttpRequestMessage(HttpMethod.Get, streamUrl);

                foreach (var h in recipe.InfoFetch.Headers)
                    streamReq.Headers.TryAddWithoutValidation(h.Key, RenderTemplate(h.Value, variables));

                var streamResp = await _http.SendAsync(streamReq, ct);
                streamResp.EnsureSuccessStatusCode();
                var streamJson = await streamResp.Content.ReadAsStringAsync();
                streamJson = UnwrapJsonP(streamJson);
                using var streamDoc = JsonDocument.Parse(streamJson);

                if (!string.IsNullOrEmpty(recipe.Stream.DownloadUrlPath))
                    downloadUrl = JsonPathGet(streamDoc.RootElement, recipe.Stream.DownloadUrlPath);

                foreach (var kv in recipe.Stream.ParseFields)
                {
                    var val = JsonPathGet(streamDoc.RootElement, kv.Value);
                    if (val != null) fields[kv.Key] = val;
                }
            }
        }

        // 从 fields 中提取信息（info + stream 解析的字段已全部合并）
        fields.TryGetValue("title", out var title);
        fields.TryGetValue("thumbnail", out var thumbnail);
        fields.TryGetValue("duration", out var durationStr);
        fields.TryGetValue("quality", out var qualityRaw);
        fields.TryGetValue("format", out var formatStr);
        int.TryParse(durationStr, out var durationSecs);

        var qualityLabel = !string.IsNullOrEmpty(formatStr) ? formatStr : qualityRaw;

        return new VideoInfo
        {
            Title = title ?? "untitled",
            ThumbnailUrl = thumbnail,
            Duration = durationSecs > 0 ? TimeSpan.FromSeconds(durationSecs) : (TimeSpan?)null,
            Quality = qualityLabel,
            PlayUrl = downloadUrl ?? string.Empty,
            Platform = recipe.Category,
            Metadata = fields
        };
    }

    private async Task<VideoDownloadResult> ExecuteDownloadAsync(
        VideoRecipe recipe,
        VideoInfo info,
        IDictionary<string, object?> variables,
        VideoDownloadOptions options,
        IProgress<VideoDownloadProgress>? progress,
        Stopwatch sw,
        CancellationToken ct)
    {
        var downloadUrl = info.PlayUrl;
        if (string.IsNullOrEmpty(downloadUrl))
            return VideoDownloadResult.Fail("未获取到视频下载地址");

        // 文件名模板
        var fileName = RenderTemplate(options.FileName ?? recipe.Download.FileName,
            MergeVariables(variables, info));

        var outputDir = string.IsNullOrEmpty(options.OutputDirectory)
            ? recipe.Download.OutputDir
            : options.OutputDirectory;

        Directory.CreateDirectory(outputDir);
        var safeName = string.Join("_", fileName.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries));
        var filePath = Path.Combine(outputDir, safeName);
        var progressPath = filePath + options.ProgressFileExtension;

        var enableResume = options.EnableResume && recipe.Download.Resume;
        long existingSize = 0;
        var resumed = false;

        if (enableResume && File.Exists(filePath) && File.Exists(progressPath))
        {
            existingSize = new FileInfo(filePath).Length;
            if (long.TryParse(File.ReadAllText(progressPath), out _) && existingSize > 0)
                resumed = true;
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, downloadUrl);

        // 设置 Referer（从 recipe headers 或 options）
        if (!string.IsNullOrEmpty(options.Referer))
            request.Headers.TryAddWithoutValidation("Referer", options.Referer);
        else if (recipe.InfoFetch.Headers.TryGetValue("Referer", out var r))
            request.Headers.TryAddWithoutValidation("Referer", RenderTemplate(r, variables));

        var ua = options.UserAgent ?? "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Safari/537.36";
        request.Headers.TryAddWithoutValidation("User-Agent", ua);

        if (resumed && existingSize > 0)
            request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(existingSize, null);

        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);

        if (!response.IsSuccessStatusCode && (int)response.StatusCode != 416)
        {
            TryDelete(progressPath);
            TryDelete(filePath);
            return VideoDownloadResult.Fail($"HTTP {(int)response.StatusCode} {response.ReasonPhrase}");
        }

        if ((int)response.StatusCode == 416)
        {
            TryDelete(progressPath);
            sw.Stop();
            return VideoDownloadResult.Ok(filePath, new FileInfo(filePath).Length, info, sw.Elapsed, resumed: true);
        }

        var totalSize = response.Content.Headers.ContentLength ?? 0;
        if (response.Content.Headers.TryGetValues("Content-Range", out var crValues))
        {
            foreach (var cr in crValues)
            {
                var idx = cr.LastIndexOf('/');
                if (idx >= 0 && long.TryParse(cr[(idx + 1)..], out var t))
                    totalSize = t;
            }
        }

        var fileMode = resumed ? FileMode.Append : FileMode.Create;
        using var contentStream = await response.Content.ReadAsStreamAsync();
        using var fileStream = new FileStream(filePath, fileMode, FileAccess.Write, FileShare.None, 81920);

        var buffer = new byte[81920];
        long downloaded = existingSize;
        int read;
        long lastReportBytes = existingSize;

        while ((read = await contentStream.ReadAsync(buffer, 0, buffer.Length, ct)) > 0)
        {
            await fileStream.WriteAsync(buffer, 0, read, ct);
            downloaded += read;

            if (enableResume && (downloaded - lastReportBytes) >= 512 * 1024)
            {
                File.WriteAllText(progressPath, totalSize.ToString());
                lastReportBytes = downloaded;
            }

            if (progress != null && (downloaded - lastReportBytes >= 1024 * 1024 || downloaded >= totalSize))
            {
                lastReportBytes = downloaded;
                var speed = sw.Elapsed.TotalSeconds > 0 ? downloaded / sw.Elapsed.TotalSeconds : 0;
                progress.Report(new VideoDownloadProgress
                {
                    DownloadedBytes = downloaded,
                    TotalBytes = totalSize,
                    BytesPerSecond = speed
                });
            }
        }

        TryDelete(progressPath);
        sw.Stop();
        return VideoDownloadResult.Ok(filePath, downloaded, info, sw.Elapsed, resumed);
    }

    // ═══════ 工具方法 ═══════

    private static string RenderTemplate(string template, IDictionary<string, object?> variables)
    {
        return TemplateRegex.Replace(template, match =>
        {
            var key = match.Groups[1].Value;
            return variables.TryGetValue(key, out var v) && v != null ? v.ToString()! : match.Value;
        });
    }

    private static IDictionary<string, object?> MergeVariables(
        IDictionary<string, object?> variables, VideoInfo info)
    {
        var merged = new Dictionary<string, object?>(variables);
        merged["title"] = info.Title;
        if (info.Metadata != null)
        {
            foreach (var kv in info.Metadata)
                merged[kv.Key] = kv.Value;
        }
        return merged;
    }

    private static string? JsonPathGet(JsonElement root, string path)
    {
        var segments = path.TrimStart('$', '.').Split('.');
        var current = root;

        foreach (var seg in segments)
        {
            // 数组索引 data.durl[0].url
            var bracketIdx = seg.IndexOf('[');
            if (bracketIdx > 0)
            {
                var propName = seg[..bracketIdx];
                var indexStr = seg[(bracketIdx + 1)..seg.IndexOf(']', bracketIdx)];

                if (!current.TryGetProperty(propName, out current))
                    return null;
                if (current.ValueKind == JsonValueKind.Array
                    && int.TryParse(indexStr, out var arrIdx)
                    && arrIdx < current.GetArrayLength())
                {
                    current = current[arrIdx];
                }

                // 继续处理可能的后缀（如 .url）
                var rest = seg[(seg.IndexOf(']', bracketIdx) + 1)..];
                if (!string.IsNullOrEmpty(rest) && rest.StartsWith("."))
                {
                    if (!current.TryGetProperty(rest.TrimStart('.'), out current))
                        return null;
                }
            }
            else
            {
                if (!current.TryGetProperty(seg, out current))
                    return null;
            }
        }

        return current.ValueKind switch
        {
            JsonValueKind.String => current.GetString(),
            JsonValueKind.Number => current.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.Null => null,
            _ => current.GetRawText()
        };
    }

    /// <summary>去除 JSONP 包装（如 QZOutputJson={...};）</summary>
    private static string UnwrapJsonP(string raw)
    {
        var s = raw.AsSpan().TrimStart();
        // QZOutputJson={...};
        if (s.StartsWith("QZOutputJson=".AsSpan(), StringComparison.Ordinal))
        {
            s = s["QZOutputJson=".Length..];
            if (s.EndsWith(";".AsSpan()))
                s = s[..^1];
            return s.ToString();
        }
        return raw;
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch { }
    }
}
