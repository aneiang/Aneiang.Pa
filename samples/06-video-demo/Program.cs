using Aneiang.Pa.Abstractions.Video;
using Aneiang.Pa.Video;

Console.OutputEncoding = System.Text.Encoding.UTF8;
Console.WriteLine("═══════════════════════════════════════════");
Console.WriteLine("  Aneiang.Pa.Video — YAML Recipe 驱动");
Console.WriteLine("═══════════════════════════════════════════\n");

// 加载外部 YAML Recipe 文件夹（覆盖嵌入资源，确保最新）
PaVideo.LoadRecipesFromFolder(Path.Combine(AppContext.BaseDirectory, "recipes"));

// 列出已注册的 Recipe
Console.WriteLine("已注册视频 Recipe:");
foreach (var r in PaVideo.ListRecipes())
{
    Console.WriteLine($"  - {r.Name,-20} {r.Category}/{r.DisplayName}");
    Console.WriteLine($"    stream.ParseFields: {r.Stream?.ParseFields?.Count ?? 0} 项");
    foreach (var kv in r.Stream?.ParseFields ?? new Dictionary<string, string>())
        Console.WriteLine($"      {kv.Key}: {kv.Value}");
}
Console.WriteLine();

// ── 方式 1：从 YAML Recipe 下载 ──
Console.WriteLine("── 方式 1：PaVideo.Source(\"BiliBili.Video\") ──\n");

var progress = new Progress<VideoDownloadProgress>(p =>
{
    Console.Write($"\r  进度: {p.Percentage,5:F1}%  {FormatSize(p.DownloadedBytes)}/{FormatSize(p.TotalBytes)}  {FormatSize((long)p.BytesPerSecond)}/s  ");
});

try
{
    var result = await PaVideo.Source("BiliBili.Video")
        .With("bvid", "BV1GJ411x7h7")
        .WithOutput("./downloads")
        .OnProgress(progress)
        .DownloadAsync();

    Console.WriteLine();

    if (result.IsSuccess)
    {
        var info = result.VideoInfo;
        Console.WriteLine($"  ✓ 下载成功!");
        Console.WriteLine($"    标题: {info?.Title}");
        Console.WriteLine($"    时长: {info?.Duration}");
        Console.WriteLine($"    清晰度: {info?.Quality}");
        Console.WriteLine($"    封面: {info?.ThumbnailUrl}");
        Console.WriteLine($"    文件: {result.OutputPath}");
        Console.WriteLine($"    大小: {FormatSize(result.FileSize)}");
        Console.WriteLine($"    耗时: {result.Elapsed.TotalSeconds:F1}s");
        Console.WriteLine($"    续传: {result.Resumed}");
    }
    else
    {
        Console.WriteLine($"  ✗ 下载失败: {result.ErrorMessage}");
    }
}
catch (Exception ex)
{
    Console.WriteLine($"\n  ✗ 异常: {ex.Message}");
}

Console.WriteLine();

// ── 方式 2：只获取信息，不下载 ──
Console.WriteLine("── 方式 2：GetInfoAsync() — 只查视频信息 ──\n");

try
{
    var info = await PaVideo.Source("BiliBili.Video")
        .With("bvid", "BV1GJ411x7h7")
        .GetInfoAsync();

    if (info != null)
    {
        Console.WriteLine($"  ✓ 标题: {info.Title}");
        Console.WriteLine($"  ✓ 时长: {info.Duration}");
        Console.WriteLine($"  ✓ 清晰度: {info.Quality}");
        Console.WriteLine($"  ✓ 封面: {info.ThumbnailUrl}");
        Console.WriteLine($"  ✓ 播放地址: {info.PlayUrl[..Math.Min(info.PlayUrl.Length, 80)]}...");
        Console.WriteLine("  （未下载，仅获取元信息）");
    }
}
catch (Exception ex)
{
    Console.WriteLine($"  ✗ 异常: {ex.Message}");
}

Console.WriteLine();

// ── 方式 3：加载外部 YAML Recipe ──
Console.WriteLine("── 方式 3：加载自定义 Recipe 文件夹 ──\n");
Console.WriteLine("  用法:");
Console.WriteLine("    PaVideo.LoadRecipesFromFolder(\"./my-recipes\");");
Console.WriteLine("    await PaVideo.Source(\"MyCustom.Video\").With(\"id\", \"xxx\").DownloadAsync();");
Console.WriteLine();

// ── 方式 4：查看 Recipe 中的 YAML 定义 ──
Console.WriteLine("── Recipe 定义（bilibili.video.yaml）──\n");
Console.WriteLine("  name: BiliBili.Video");
Console.WriteLine("  info:");
Console.WriteLine("    url: https://api.bilibili.com/x/web-interface/view?bvid={bvid}");
Console.WriteLine("  parse:");
Console.WriteLine("    title: $.data.title");
Console.WriteLine("    thumbnail: $.data.pic");
Console.WriteLine("    cid: $.data.cid");
Console.WriteLine("  stream:");
Console.WriteLine("    url: https://api.bilibili.com/x/player/playurl?bvid={bvid}&cid={cid}&qn=80&fnval=1");
Console.WriteLine("    download_url: $.data.durl[0].url");
Console.WriteLine("  download:");
Console.WriteLine("    file_name: \"{title}.mp4\"");
Console.WriteLine("    resume: true");

Console.WriteLine("\n═══════════════════════════════════════════");
Console.WriteLine("  示例完成");
Console.WriteLine("═══════════════════════════════════════════");

static string FormatSize(long bytes) => bytes switch
{
    >= 1024L * 1024 * 1024 => $"{bytes / (1024.0 * 1024 * 1024):F2} GB",
    >= 1024 * 1024 => $"{bytes / (1024.0 * 1024):F2} MB",
    >= 1024 => $"{bytes / 1024.0:F2} KB",
    _ => $"{bytes} B"
};
