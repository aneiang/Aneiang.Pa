using System.Collections.Generic;

namespace Aneiang.Pa.Abstractions.Video;

/// <summary>视频抓取 Recipe（对应一个 .video.yaml 文件）</summary>
public sealed class VideoRecipe
{
    /// <summary>唯一标识</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>分类</summary>
    public string? Category { get; init; }

    /// <summary>展示名</summary>
    public string? DisplayName { get; init; }

    /// <summary>获取视频元信息的请求（Step 1）</summary>
    public VideoFetchSpec InfoFetch { get; init; } = new();

    /// <summary>从 Info 响应中提取字段（Step 2）</summary>
    public IDictionary<string, string> InfoFields { get; init; } = new Dictionary<string, string>();

    /// <summary>获取视频流地址的请求（Step 3，可选）</summary>
    public VideoStreamSpec? Stream { get; init; }

    /// <summary>下载配置（Step 4）</summary>
    public VideoDownloadSpec Download { get; init; } = new();
}

/// <summary>视频信息获取请求</summary>
public sealed class VideoFetchSpec
{
    /// <summary>HTTP 方法</summary>
    public string Method { get; init; } = "GET";

    /// <summary>请求 URL（支持 {变量} 模板）</summary>
    public string Url { get; init; } = string.Empty;

    /// <summary>自定义请求头</summary>
    public IDictionary<string, string> Headers { get; init; } = new Dictionary<string, string>();
}

/// <summary>视频流地址获取（二次 API 请求 / 直接拼接）</summary>
public sealed class VideoStreamSpec
{
    /// <summary>流地址 API URL（支持 {变量} 模板，为空则跳过二次 API 请求）</summary>
    public string Url { get; init; } = string.Empty;

    /// <summary>JSONPath 提取下载 URL（二次 API 响应中提取）</summary>
    public string DownloadUrlPath { get; init; } = string.Empty;

    /// <summary>下载 URL 模板（从 info 响应字段拼接，如 {base_url}{fn}?vkey={fvkey}）</summary>
    public string DownloadUrlTemplate { get; init; } = string.Empty;

    /// <summary>从流响应中提取额外字段（如 quality, format 等）</summary>
    public IDictionary<string, string> ParseFields { get; init; } = new Dictionary<string, string>();
}

/// <summary>下载配置</summary>
public sealed class VideoDownloadSpec
{
    /// <summary>输出目录</summary>
    public string OutputDir { get; init; } = "./downloads";

    /// <summary>文件名模板（支持 {title} 等变量）</summary>
    public string FileName { get; init; } = "{title}.mp4";

    /// <summary>是否断点续传</summary>
    public bool Resume { get; init; } = true;
}
