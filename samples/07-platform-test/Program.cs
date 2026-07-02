using System.Diagnostics;
using System.Net;
using System.Text.Json;

Console.OutputEncoding = System.Text.Encoding.UTF8;
Console.WriteLine("═══════════════════════════════════════════");
Console.WriteLine("  多平台视频 API 可行性测试");
Console.WriteLine("═══════════════════════════════════════════\n");

const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Safari/537.36";

using var handler = new HttpClientHandler
{
    AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
};
using var http = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(5) };
http.DefaultRequestHeaders.Add("User-Agent", UserAgent);

// ═══════════════════════════════════════════
// 1. 腾讯视频 (Tencent Video)
// ═══════════════════════════════════════════
Console.WriteLine("─── 1. 腾讯视频 ───\n");

var tencentVids = new[] { "c0329j2hqcf", "b0136et5ztz", "e3549r4j7tc" };

foreach (var vid in tencentVids)
{
    await TestTencentVideo(http, vid);
}

// ═══════════════════════════════════════════
// 2. 爱奇艺 (iQiYi)
// ═══════════════════════════════════════════
Console.WriteLine("\n─── 2. 爱奇艺 ───\n");

await TestIQiYi(http);


// ═══════════ 腾讯视频测试 ═══════════
async Task TestTencentVideo(HttpClient http, string vid)
{
    Console.WriteLine($"测试 VID: {vid}");
    try
    {
        // Step 1: getinfo API
        var url = $"https://vv.video.qq.com/getinfo?vids={vid}&platform=101001&charge=0&otype=json";
        http.DefaultRequestHeaders.Referrer = new Uri("https://v.qq.com/");
        var resp = await http.GetStringAsync(url);

        // 腾讯API返回格式: QZOutputJson={...};
        var json = resp;
        if (json.StartsWith("QZOutputJson="))
            json = json["QZOutputJson=".Length..];
        if (json.EndsWith(";"))
            json = json[..^1];

        Console.WriteLine($"  getinfo 响应 (前 500 字符):");
        Console.WriteLine($"  {Truncate(json, 500)}");

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        // 检查返回码
        if (root.TryGetProperty("code", out var code))
        {
            Console.WriteLine($"  返回码: {code}");

            if (root.TryGetProperty("vl", out var vl) && vl.TryGetProperty("vi", out var vi) && vi.GetArrayLength() > 0)
            {
                var videoInfo = vi[0];
                Console.WriteLine($"  视频条目数: {vi.GetArrayLength()}");

                if (videoInfo.TryGetProperty("ti", out var ti))
                    Console.WriteLine($"  标题: {ti}");

                if (videoInfo.TryGetProperty("td", out var td))
                    Console.WriteLine($"  时长(秒): {td}");

                // 检查清晰度列表
                if (videoInfo.TryGetProperty("fl", out var fl) && fl.TryGetProperty("fi", out var fi))
                {
                    Console.WriteLine($"  可用清晰度: {fi.GetArrayLength()} 种");
                    foreach (var f in fi.EnumerateArray())
                    {
                        var fName = f.TryGetProperty("name", out var nm) ? nm.GetString() : "?";
                        var fId = f.TryGetProperty("id", out var fid) ? fid.GetInt32() : 0;
                        Console.WriteLine($"    - {fName} (id={fId})");
                    }
                }

                // 检查是否有 ul (url list)
                if (videoInfo.TryGetProperty("ul", out var ul) && ul.TryGetProperty("ui", out var ui) && ui.GetArrayLength() > 0)
                {
                    var ui0 = ui[0];
                    if (ui0.TryGetProperty("url", out var baseUrl))
                        Console.WriteLine($"  基础URL: {baseUrl}");

                    // fn, fvkey
                    if (videoInfo.TryGetProperty("fn", out var fn))
                        Console.WriteLine($"  文件名: {fn}");
                    if (videoInfo.TryGetProperty("fvkey", out var fvkey))
                        Console.WriteLine($"  fvkey: {fvkey}");

                    // 尝试拼接下载URL
                    var dt = vi.GetArrayLength() > 1 ? vi[1] : videoInfo;
                    if (dt.TryGetProperty("ul", out var dul)
                        && dul.TryGetProperty("ui", out var dui)
                        && dui.GetArrayLength() > 0)
                    {
                        var dui0 = dui[0];
                        var baseU = dui0.TryGetProperty("url", out var bu) ? bu.GetString() : "";
                        var downloadFn = dt.TryGetProperty("fn", out var dfn) ? dfn.GetString() : "";
                        var downloadFvkey = dt.TryGetProperty("fvkey", out var dfk) ? dfk.GetString() : "";
                        Console.WriteLine($"  高清文件: fn={downloadFn}, fvkey={downloadFvkey}");

                        if (!string.IsNullOrEmpty(baseU) && !string.IsNullOrEmpty(downloadFn) && !string.IsNullOrEmpty(downloadFvkey))
                        {
                            var fullUrl = $"{baseU}{downloadFn}?vkey={downloadFvkey}";
                            Console.WriteLine($"  拼接后的下载URL: {Truncate(fullUrl, 200)}");
                        }
                    }
                }
                else
                {
                    Console.WriteLine($"  ⚠ 无法获取下载信息 (ul/ui 缺失)");
                }
            }
            else
            {
                Console.WriteLine($"  ⚠ 无法解析视频数据 (vl/vi 缺失)");
            }
        }
        else
        {
            Console.WriteLine($"  ⚠ 未找到返回码字段");
        }

        Console.WriteLine();
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"  ✗ HTTP 错误: {ex.StatusCode} - {ex.Message}");
        Console.WriteLine();
    }
    catch (Exception ex)
    {
        Console.WriteLine($"  ✗ 错误: {ex.Message}");
        Console.WriteLine();
    }
}


// ═══════════ 爱奇艺测试 ═══════════
async Task TestIQiYi(HttpClient http)
{
    // 爱奇艺的接口需要 tvid (通常是纯数字)
    // 先尝试从页面获取 tvid
    Console.WriteLine("测试爱奇艺主页...");
    try
    {
        http.DefaultRequestHeaders.Referrer = new Uri("https://www.iqiyi.com/");
        var pageResp = await http.GetAsync("https://www.iqiyi.com/");
        Console.WriteLine($"  主页状态: {(int)pageResp.StatusCode}");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"  主页访问失败: {ex.Message}");
    }

    // 尝试直接调用 DASH API (需要 tvid 和 vf 签名)
    // 爱奇艺 DASH 接口格式: https://cache.video.iqiyi.com/dash?tvid=...&bid=...&vf=...
    // vf 参数需要 cmd5x 算法计算
    Console.WriteLine("\n  爱奇艺 DASH API 说明:");
    Console.WriteLine("  接口格式: https://cache.video.iqiyi.com/dash?tvid={tvid}&bid=300&vf={signature}");
    Console.WriteLine("  vf 参数由 cmd5x 算法生成（基于 MD5 + salt 的 WASM 实现）");
    Console.WriteLine("  ⚠ vf 签名无法通过纯 YAML 声明实现，需要 C# 代码调用 JS/WASM 引擎");

    // 尝试爱奇艺的公开信息 API（无需签名）
    var testVid = "19rrhn9jco";
    Console.WriteLine($"\n  测试爱奇艺公开接口 (vid={testVid}):");
    try
    {
        var infoUrl = $"https://pcw-api.iqiyi.com/video/video/playinfo?vid={testVid}&m=1";
        Console.WriteLine($"  请求: {infoUrl}");
        var resp = await http.GetAsync(infoUrl);
        Console.WriteLine($"  状态: {(int)resp.StatusCode}");
        if (resp.IsSuccessStatusCode)
        {
            var body = await resp.Content.ReadAsStringAsync();
            Console.WriteLine($"  响应 (前 300): {Truncate(body, 300)}");
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"  失败: {ex.Message}");
    }
}


// ═══════════════════════════════════════════
// 3. 腾讯视频 完整下载验证
// ═══════════════════════════════════════════
Console.WriteLine("\n─── 3. 腾讯视频 下载验证 ───\n");

await TestTencentDownload(http, "c0329j2hqcf", "你瞒我瞒 剧场版");
await TestTencentDownload(http, "b0136et5ztz", "解密潮汕多神信仰");

async Task TestTencentDownload(HttpClient http, string vid, string desc)
{
    Console.WriteLine($"━━━ {desc} (vid={vid}) ━━━");
    try
    {
        var url = $"https://vv.video.qq.com/getinfo?vids={vid}&platform=101001&charge=0&otype=json";
        var respJson = await http.GetStringAsync(url);
        if (respJson.StartsWith("QZOutputJson="))
            respJson = respJson["QZOutputJson=".Length..];
        if (respJson.EndsWith(";"))
            respJson = respJson[..^1];

        using var doc = JsonDocument.Parse(respJson);
        var vi = doc.RootElement.GetProperty("vl").GetProperty("vi")[0];

        var title = vi.GetProperty("ti").GetString()!;
        var duration = ParseDouble(vi.GetProperty("td"));
        var fn = vi.GetProperty("fn").GetString()!;
        var fvkey = vi.GetProperty("fvkey").GetString()!;
        var fs = ParseDouble(vi.GetProperty("fs"));

        var ul = vi.GetProperty("ul");
        var ui = ul.GetProperty("ui");
        // 选第一个可用的 URL
        var baseUrl = "";
        foreach (var u in ui.EnumerateArray())
        {
            baseUrl = u.GetProperty("url").GetString()!;
            if (!string.IsNullOrEmpty(baseUrl)) break;
        }

        var videoUrl = $"{baseUrl}{fn}?vkey={fvkey}";

        var fiList = doc.RootElement.GetProperty("fl").GetProperty("fi");
        var best = fiList.EnumerateArray().MaxBy(f => f.GetProperty("br").GetInt32())!;
        var qName = best.GetProperty("name").GetString();
        var qRes = best.GetProperty("cname").GetString();

        Console.WriteLine($"  标题: {title}");
        Console.WriteLine($"  时长: {TimeSpan.FromSeconds(duration)}");
        Console.WriteLine($"  清晰度: {qRes} ({qName})");
        Console.WriteLine($"  大小: {fs / 1024 / 1024:F2} MB");

        Console.Write("  下载中... ");
        var sw = Stopwatch.StartNew();
        using var req = new HttpRequestMessage(HttpMethod.Get, videoUrl);
        req.Headers.Referrer = new Uri("https://v.qq.com/");
        using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead);

        if (!resp.IsSuccessStatusCode)
        {
            Console.WriteLine($"✗ HTTP {(int)resp.StatusCode}");
            Console.WriteLine();
            return;
        }

        var dir = Path.Combine(AppContext.BaseDirectory, "downloads");
        Directory.CreateDirectory(dir);
        var safeName = string.Join("_", title.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries));
        var fp = Path.Combine(dir, $"{safeName}.mp4");

        await using var cs = await resp.Content.ReadAsStreamAsync();
        await using var fsStream = File.Create(fp);
        await cs.CopyToAsync(fsStream);

        sw.Stop();
        var actual = new FileInfo(fp).Length;
        Console.WriteLine($"✓ 成功! {actual / 1024.0 / 1024:F2} MB, 耗时 {sw.Elapsed.TotalSeconds:F1}s");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"  ✗ 失败: {ex.Message}");
    }
    Console.WriteLine();
}


static string Truncate(string text, int maxLen)
{
    return text.Length <= maxLen ? text : text[..maxLen] + "...";
}

static double ParseDouble(JsonElement elem)
{
    return elem.ValueKind == JsonValueKind.Number ? elem.GetDouble()
         : elem.ValueKind == JsonValueKind.String && double.TryParse(elem.GetString(), out var d) ? d
         : 0;
}

// ═══════════════════════════════════════════
// 4. 通过 Aneiang.Pa.Video Recipe 下载腾讯视频
// ═══════════════════════════════════════════
Console.WriteLine("\n─── 4. Aneiang.Pa.Video Recipe 方式 ───\n");

Console.WriteLine("已注册的视频 Recipe:");
foreach (var r in Aneiang.Pa.Video.PaVideo.ListRecipes())
{
    Console.WriteLine($"  - {r.Name,-22} {r.Category,-12} {r.DisplayName}");
    if (r.Stream != null)
    {
        Console.WriteLine($"    stream.url: {(string.IsNullOrEmpty(r.Stream.Url) ? "(空-模板拼接)" : r.Stream.Url)}");
        Console.WriteLine($"    template:   {(string.IsNullOrEmpty(r.Stream.DownloadUrlTemplate) ? "(空)" : r.Stream.DownloadUrlTemplate)}");
    }
}
Console.WriteLine();

var testVid = "b0136et5ztz";
Console.WriteLine($"测试 Recipe 方式下载 (vid={testVid}):");
try
{
    var result = await Aneiang.Pa.Video.PaVideo
        .Source("Tencent.Video")
        .With("vid", testVid)
        .DownloadAsync();

    if (result.IsSuccess)
    {
        Console.WriteLine($"  ✓ 成功! {result.FileSize / 1024.0 / 1024:F2} MB, 耗时 {result.Elapsed.TotalSeconds:F1}s");
        Console.WriteLine($"  标题: {result.VideoInfo?.Title}");
        Console.WriteLine($"  路径: {result.OutputPath}");
    }
    else
    {
        Console.WriteLine($"  ✗ 失败: {result.ErrorMessage}");
    }
}
catch (Exception ex)
{
    Console.WriteLine($"  ✗ 异常: {ex.Message}");
}
