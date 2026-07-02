using System.Diagnostics;
using System.Text.Json;

Console.OutputEncoding = System.Text.Encoding.UTF8;
Console.WriteLine("═══════════════════════════════════════════");
Console.WriteLine("  BiliBili 视频爬取 PoC");
Console.WriteLine("═══════════════════════════════════════════\n");

const string Bvid = "BV1GJ411x7h7";
const string OutputDir = "./downloads";
const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Safari/537.36";
var outputDir = Path.Combine(AppContext.BaseDirectory, OutputDir);
Directory.CreateDirectory(outputDir);

using var http = new HttpClient();
http.DefaultRequestHeaders.Add("User-Agent", UserAgent);
http.DefaultRequestHeaders.Add("Referer", "https://www.bilibili.com");
http.Timeout = TimeSpan.FromMinutes(10);

try
{
    // ═══ Step 1: 获取视频信息 ═══
    Console.WriteLine("[Step 1] 获取视频信息...");
    var viewUrl = $"https://api.bilibili.com/x/web-interface/view?bvid={Bvid}";
    var viewResp = await http.GetStringAsync(viewUrl);
    using var viewDoc = JsonDocument.Parse(viewResp);
    var viewRoot = viewDoc.RootElement;
    if (viewRoot.GetProperty("code").GetInt32() != 0)
    {
        Console.WriteLine($"  错误: {viewRoot.GetProperty("message").GetString()}");
        return 1;
    }
    var vd = viewRoot.GetProperty("data");
    var title = vd.GetProperty("title").GetString() ?? "untitled";
    var cid = vd.GetProperty("cid").GetInt64();
    var duration = vd.GetProperty("duration").GetInt32();
    var pic = vd.GetProperty("pic").GetString();
    Console.WriteLine($"  ✓ 标题: {title}");
    Console.WriteLine($"  ✓ cid: {cid}, 时长: {TimeSpan.FromSeconds(duration)}");
    Console.WriteLine($"  ✓ 封面: {pic}\n");

    // ═══ Step 2: 获取播放地址（尝试多种策略） ═══
    Console.WriteLine("[Step 2] 获取视频流地址...\n");

    async Task<PlayUrlResult?> TryGetPlayUrl(string label, int fnval)
    {
        var url = $"https://api.bilibili.com/x/player/playurl?bvid={Bvid}&cid={cid}&qn=80&fnval={fnval}&fnver=0&fourk=1";
        var resp = await http.GetStringAsync(url);
        using var doc = JsonDocument.Parse(resp);
        var root = doc.RootElement;
        if (root.GetProperty("code").GetInt32() != 0)
        {
            Console.WriteLine($"  [{label}] API 错误: {root.GetProperty("message").GetString()}");
            return null;
        }
        var data = root.GetProperty("data");
        var quality = data.GetProperty("quality").GetInt32();
        var format = data.GetProperty("format").GetString();

        Console.WriteLine($"  [{label}] quality={quality}, format={format}");

        var result = new PlayUrlResult();

        // durl（直链 MP4/FLV）
        if (data.TryGetProperty("durl", out var durls) && durls.GetArrayLength() > 0)
        {
            foreach (var d in durls.EnumerateArray())
            {
                result.Durls.Add(new StreamItem
                {
                    Order = d.GetProperty("order").GetInt32(),
                    Url = d.GetProperty("url").GetString()!,
                    Size = d.GetProperty("size").GetInt64()
                });
            }
            Console.WriteLine($"    durl: {result.Durls.Count} 段, 总大小 {FormatSize(result.Durls.Sum(x => x.Size))}");
        }

        // DASH（音视频分离）
        if (data.TryGetProperty("dash", out var dash))
        {
            foreach (var v in dash.GetProperty("video").EnumerateArray())
            {
                result.DashVideos.Add(new DashStream
                {
                    Quality = v.GetProperty("id").GetInt32(),
                    Codec = v.GetProperty("codecs").GetString() ?? "",
                    Width = v.GetProperty("width").GetInt32(),
                    Height = v.GetProperty("height").GetInt32(),
                    Bandwidth = v.GetProperty("bandwidth").GetInt64(),
                    BaseUrl = v.GetProperty("baseUrl").GetString()!
                });
            }
            foreach (var a in dash.GetProperty("audio").EnumerateArray())
            {
                result.DashAudios.Add(new DashStream
                {
                    Quality = a.GetProperty("id").GetInt32(),
                    Codec = a.GetProperty("codecs").GetString() ?? "",
                    Bandwidth = a.GetProperty("bandwidth").GetInt64(),
                    BaseUrl = a.GetProperty("baseUrl").GetString()!
                });
            }
            Console.WriteLine($"    DASH: {result.DashVideos.Count} 视频流 + {result.DashAudios.Count} 音频流");
        }

        return result;
    }

    // 策略 A: fnval=1（传统直链，优先）
    var result1 = await TryGetPlayUrl("策略A fnval=1 (直链)", 1);
    // 策略 B: fnval=4048（DASH，备选）
    var result2 = await TryGetPlayUrl("策略B fnval=4048 (DASH)", 4048);

    var bestResult = (result1?.Durls.Count > 0) ? result1
                   : (result2?.Durls.Count > 0) ? result2
                   : result2; // 都没有 durl 就用 DASH

    if (bestResult == null)
    {
        Console.WriteLine("  所有策略均失败，无法获取视频流");
        return 1;
    }

    Console.WriteLine();

    // ═══ Step 3: 下载 ═══
    var safeTitle = string.Join("_", title.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries));

    if (bestResult.Durls.Count > 0)
    {
        Console.WriteLine("[Step 3] 直链下载模式\n");
        await DownloadDirect(http, bestResult.Durls, outputDir, safeTitle, UserAgent);
    }
    else if (bestResult.DashVideos.Count > 0 && bestResult.DashAudios.Count > 0)
    {
        Console.WriteLine("[Step 3] DASH 下载模式（需 ffmpeg 合并）\n");
        var bestVideo = bestResult.DashVideos.OrderByDescending(v => v.Bandwidth).First();
        var bestAudio = bestResult.DashAudios.OrderByDescending(a => a.Bandwidth).First();

        Console.WriteLine($"  视频: {bestVideo.Width}x{bestVideo.Height} {bestVideo.Codec} {FormatSize(bestVideo.Bandwidth)}/s");
        Console.WriteLine($"  音频: {bestAudio.Codec} {FormatSize(bestAudio.Bandwidth)}/s\n");

        Console.WriteLine("  [INFO] 系统未安装 ffmpeg，下载音视频分片但不合并。");
        Console.WriteLine("  安装 ffmpeg 后执行: ffmpeg -i video.m4s -i audio.m4s -c copy output.mp4\n");

        var videoPath = Path.Combine(outputDir, safeTitle + "_video.m4s");
        var audioPath = Path.Combine(outputDir, safeTitle + "_audio.m4s");

        await DownloadFile(http, bestVideo.BaseUrl, videoPath, "视频", UserAgent);
        Console.WriteLine();
        await DownloadFile(http, bestAudio.BaseUrl, audioPath, "音频", UserAgent);

        Console.WriteLine($"\n  ✓ 分片下载完成!");
        Console.WriteLine($"  视频: {videoPath} ({FormatSize(new FileInfo(videoPath).Length)})");
        Console.WriteLine($"  音频: {audioPath} ({FormatSize(new FileInfo(audioPath).Length)})");

        // 尝试用 ffmpeg 合并
        await TryMerge(videoPath, audioPath, Path.Combine(outputDir, safeTitle + ".mp4"));
    }
    else
    {
        Console.WriteLine("[Step 3] 无可用下载源");
    }

    Console.WriteLine("\n═══════════════════════════════════════════");
    Console.WriteLine("  PoC 验证完成！");
    Console.WriteLine("═══════════════════════════════════════════");
    return 0;
}
catch (Exception ex)
{
    Console.WriteLine($"\n  ✗ 错误: {ex.Message}");
    Console.WriteLine(ex.StackTrace);
    return 1;
}

// ═══════════ 辅助方法 ═══════════

static async Task DownloadDirect(HttpClient http, List<StreamItem> durls, string dir, string name, string ua)
{
    var totalSize = durls.Sum(d => d.Size);
    Console.WriteLine($"  总大小: {FormatSize(totalSize)}, {durls.Count} 段\n");

    var ext = durls[0].Url.Contains(".mp4", StringComparison.OrdinalIgnoreCase) ? ".mp4" : ".flv";
    var filePath = Path.Combine(dir, name + ext);

    var sw = Stopwatch.StartNew();
    using var fs = File.Create(filePath);
    long downloaded = 0;

    for (int i = 0; i < durls.Count; i++)
    {
        var seg = durls[i];
        Console.Write($"  [{i + 1}/{durls.Count}] 下载 {FormatSize(seg.Size)}...");

        using var req = new HttpRequestMessage(HttpMethod.Get, seg.Url);
        req.Headers.Add("Referer", "https://www.bilibili.com");
        req.Headers.Add("User-Agent", ua);

        using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead);
        resp.EnsureSuccessStatusCode();

        using var stream = await resp.Content.ReadAsStreamAsync();
        var buffer = new byte[81920];
        int read;
        long segDownloaded = 0;
        var segSize = resp.Content.Headers.ContentLength ?? seg.Size;

        while ((read = await stream.ReadAsync(buffer)) > 0)
        {
            await fs.WriteAsync(buffer.AsMemory(0, read));
            segDownloaded += read;
            downloaded += read;
        }
        Console.WriteLine($" ✓");
    }

    sw.Stop();
    Console.WriteLine($"\n  ✓ 下载完成! {FormatSize(downloaded)}, 耗时 {sw.Elapsed.TotalSeconds:F1}s");
    Console.WriteLine($"  文件: {filePath}");
}

static async Task DownloadFile(HttpClient http, string url, string path, string label, string ua)
{
    Console.Write($"  下载{label}: {path} ... ");

    using var req = new HttpRequestMessage(HttpMethod.Get, url);
    req.Headers.Add("Referer", "https://www.bilibili.com");
    req.Headers.Add("User-Agent", ua);

    using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead);
    resp.EnsureSuccessStatusCode();

    using var stream = await resp.Content.ReadAsStreamAsync();
    using var fs = File.Create(path);
    var buffer = new byte[81920];
    long total = 0;
    int read;
    var sw = Stopwatch.StartNew();
    long lastReport = 0;
    var totalLen = resp.Content.Headers.ContentLength ?? 0;

    while ((read = await stream.ReadAsync(buffer)) > 0)
    {
        await fs.WriteAsync(buffer.AsMemory(0, read));
        total += read;
        if (total - lastReport >= 1024 * 1024 || total == totalLen)
        {
            lastReport = total;
            var pct = totalLen > 0 ? (double)total / totalLen * 100 : 0;
            Console.Write($"\r  下载{label}: {pct,5:F1}% {FormatSize(total)}");
        }
    }
    sw.Stop();
    Console.WriteLine($" ✓ 耗时 {sw.Elapsed.TotalSeconds:F1}s");
}

static async Task TryMerge(string videoPath, string audioPath, string outputPath)
{
    try
    {
        Console.Write("\n  尝试 ffmpeg 合并... ");
        var psi = new ProcessStartInfo("ffmpeg")
        {
            Arguments = $"-i \"{videoPath}\" -i \"{audioPath}\" -c copy -y \"{outputPath}\"",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        using var proc = Process.Start(psi);
        if (proc == null)
        {
            Console.WriteLine("✗ ffmpeg 不可用");
            return;
        }
        await proc.WaitForExitAsync();
        if (proc.ExitCode == 0)
        {
            Console.WriteLine("✓ 合并成功!");
            Console.WriteLine($"  文件: {outputPath} ({FormatSize(new FileInfo(outputPath).Length)})");
            // 清理分片
            File.Delete(videoPath);
            File.Delete(audioPath);
            Console.WriteLine("  已清理临时分片");
        }
        else
        {
            Console.WriteLine($"✗ ffmpeg 退出码 {proc.ExitCode}");
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"✗ {ex.Message}");
    }
}

static string FormatSize(long bytes) => bytes switch
{
    >= 1024L * 1024 * 1024 => $"{bytes / (1024.0 * 1024 * 1024):F2} GB",
    >= 1024 * 1024 => $"{bytes / (1024.0 * 1024):F2} MB",
    >= 1024 => $"{bytes / 1024.0:F2} KB",
    _ => $"{bytes} B"
};

// ═══════════ 模型 ═══════════
class PlayUrlResult
{
    public List<StreamItem> Durls { get; } = new();
    public List<DashStream> DashVideos { get; } = new();
    public List<DashStream> DashAudios { get; } = new();
}

class StreamItem
{
    public int Order { get; set; }
    public string Url { get; set; } = "";
    public long Size { get; set; }
}

class DashStream
{
    public int Quality { get; set; }
    public string Codec { get; set; } = "";
    public int Width { get; set; }
    public int Height { get; set; }
    public long Bandwidth { get; set; }
    public string BaseUrl { get; set; } = "";
}
