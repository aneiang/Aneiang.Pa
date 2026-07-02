namespace Aneiang.Pa.Abstractions.Video;

/// <summary>下载进度</summary>
public sealed class VideoDownloadProgress
{
    /// <summary>已下载字节数</summary>
    public long DownloadedBytes { get; init; }

    /// <summary>总字节数（0 表示未知）</summary>
    public long TotalBytes { get; init; }

    /// <summary>进度百分比 0-100</summary>
    public double Percentage => TotalBytes > 0 ? (double)DownloadedBytes / TotalBytes * 100 : 0;

    /// <summary>下载速度（字节/秒）</summary>
    public double BytesPerSecond { get; init; }
}

/// <summary>视频下载配置</summary>
public sealed class VideoDownloadOptions
{
    /// <summary>输出目录</summary>
    public string OutputDirectory { get; init; } = "./downloads";

    /// <summary>输出文件名（不含扩展名，为空则用视频标题）</summary>
    public string? FileName { get; init; }

    /// <summary>是否启用断点续传</summary>
    public bool EnableResume { get; init; } = true;

    /// <summary>下载超时（秒）</summary>
    public int TimeoutSeconds { get; init; } = 600;

    /// <summary>User-Agent</summary>
    public string? UserAgent { get; init; }

    /// <summary>自定义 HTTP 请求头</summary>
    public string? Referer { get; init; }

    /// <summary>代理地址</summary>
    public string? ProxyUrl { get; init; }

    /// <summary>保存进度的临时文件后缀</summary>
    public string ProgressFileExtension { get; init; } = ".vprogress";
}
