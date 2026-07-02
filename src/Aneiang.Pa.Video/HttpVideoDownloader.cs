using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Aneiang.Pa.Abstractions.Video;

namespace Aneiang.Pa.Video;

/// <summary>基于 HTTP 的视频下载器，支持断点续传</summary>
public sealed class HttpVideoDownloader : IVideoDownloader
{
    private readonly HttpClient _http;

    /// <summary>初始化下载器</summary>
    public HttpVideoDownloader()
    {
        var handler = new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        };
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(10) };
    }

    /// <inheritdoc />
    public async Task<VideoDownloadResult> DownloadAsync(
        string url,
        VideoDownloadOptions options,
        IProgress<VideoDownloadProgress>? progress = null,
        CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var resumed = false;
        var outputDir = options.OutputDirectory;
        Directory.CreateDirectory(outputDir);

        var ext = DetermineExtension(url);
        var fileName = (options.FileName ?? "video") + ext;
        var filePath = Path.Combine(outputDir, fileName);
        var progressPath = filePath + options.ProgressFileExtension;

        long existingSize = 0;
        long totalSize = 0;

        // 断点续传：检查已有文件
        if (options.EnableResume && File.Exists(filePath) && File.Exists(progressPath))
        {
            existingSize = new FileInfo(filePath).Length;
            var savedTotal = File.ReadAllText(progressPath);
            if (long.TryParse(savedTotal, out var savedTotalSize) && existingSize > 0)
            {
                totalSize = savedTotalSize;
                resumed = true;
            }
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, url);

        if (!string.IsNullOrEmpty(options.UserAgent))
            request.Headers.TryAddWithoutValidation("User-Agent", options.UserAgent);

        if (!string.IsNullOrEmpty(options.Referer))
            request.Headers.TryAddWithoutValidation("Referer", options.Referer);

        if (resumed && existingSize > 0)
            request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(existingSize, null);

        if (!string.IsNullOrEmpty(options.ProxyUrl))
        {
            _http.Dispose();
            throw new NotSupportedException("代理功能需在构造函数中通过 HttpClientHandler 配置");
        }

        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);

        if (!response.IsSuccessStatusCode && (int)response.StatusCode != 416)
        {
            // 清理断点续传状态
            if (File.Exists(progressPath))
                File.Delete(progressPath);
            CleanupPartial(filePath);

            return VideoDownloadResult.Fail(
                $"HTTP {(int)response.StatusCode} {response.ReasonPhrase}");
        }

        // 416 = Range Not Satisfiable，说明已下载完整
        if ((int)response.StatusCode == 416)
        {
            File.Delete(progressPath);
            sw.Stop();
            var fi = new FileInfo(filePath);
            return VideoDownloadResult.Ok(filePath, fi.Length, null, sw.Elapsed, resumed: true);
        }

        // 确定总大小
        if (response.Content.Headers.ContentLength.HasValue)
        {
            totalSize = response.Content.Headers.ContentLength.Value;
        }
        else if (resumed)
        {
            // 没有 Content-Length 就无法续传
            CleanupPartial(filePath);
            resumed = false;
            existingSize = 0;
            if (File.Exists(progressPath))
                File.Delete(progressPath);
        }

        // 如果服务器返回了 Content-Range，从中提取总大小
        if (response.Content.Headers.TryGetValues("Content-Range", out var crValues))
        {
            foreach (var cr in crValues)
            {
                var slashIdx = cr.LastIndexOf('/');
                if (slashIdx >= 0 && long.TryParse(cr[(slashIdx + 1)..], out var crTotal))
                    totalSize = crTotal;
            }
        }

        var fileMode = resumed ? FileMode.Append : FileMode.Create;
        using var contentStream = await response.Content.ReadAsStreamAsync();
        using var fileStream = new FileStream(filePath, fileMode, FileAccess.Write, FileShare.None, 81920);

        var buffer = new byte[81920];
        long downloaded = existingSize;
        int read;
        long lastReportBytes = existingSize;
        const long reportInterval = 1024 * 1024; // 每 1MB 汇报一次

        try
        {
            while ((read = await contentStream.ReadAsync(buffer, 0, buffer.Length, ct)) > 0)
            {
                await fileStream.WriteAsync(buffer, 0, read, ct);
                downloaded += read;

                // 持久化进度
                if (resumed && (downloaded - lastReportBytes) >= 512 * 1024)
                {
                    File.WriteAllText(progressPath, totalSize.ToString());
                    lastReportBytes = downloaded;
                }

                // 回调进度：每 1MB 汇报
                if (progress != null && (downloaded - lastReportBytes >= reportInterval || downloaded >= totalSize))
                {
                    lastReportBytes = downloaded;
                    var elapsedSec = sw.Elapsed.TotalSeconds;
                    var speed = elapsedSec > 0 ? downloaded / elapsedSec : 0;

                    progress.Report(new VideoDownloadProgress
                    {
                        DownloadedBytes = downloaded,
                        TotalBytes = totalSize,
                        BytesPerSecond = speed
                    });
                }
            }
        }
        catch (Exception)
        {
            // 保存进度用于续传
            if (resumed)
                File.WriteAllText(progressPath, totalSize.ToString());
            else if (!totalSize.Equals(0))
                CleanupPartial(filePath);
            throw;
        }

        File.Delete(progressPath);
        sw.Stop();

        return VideoDownloadResult.Ok(filePath, downloaded, null, sw.Elapsed, resumed);
    }

    private static string DetermineExtension(string url)
    {
        var uri = new Uri(url);
        var path = uri.AbsolutePath;
        var ext = Path.GetExtension(path)?.ToLowerInvariant();

        if (!string.IsNullOrEmpty(ext) && (ext == ".mp4" || ext == ".flv" || ext == ".mkv" || ext == ".webm" || ext == ".avi" || ext == ".mov"))
            return ext;

        // 默认 .mp4
        return ".mp4";
    }

    private static void CleanupPartial(string filePath)
    {
        try { File.Delete(filePath); } catch { }
    }
}
