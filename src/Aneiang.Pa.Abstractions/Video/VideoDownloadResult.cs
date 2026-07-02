using System;
using System.Collections.Generic;

namespace Aneiang.Pa.Abstractions.Video;

/// <summary>视频元信息</summary>
public sealed class VideoInfo
{
    /// <summary>标题</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>封面图 URL</summary>
    public string? ThumbnailUrl { get; init; }

    /// <summary>时长</summary>
    public TimeSpan? Duration { get; init; }

    /// <summary>清晰度标签</summary>
    public string? Quality { get; init; }

    /// <summary>视频播放地址</summary>
    public string PlayUrl { get; init; } = string.Empty;

    /// <summary>来源平台</summary>
    public string? Platform { get; init; }

    /// <summary>其他元数据</summary>
    public IDictionary<string, string> Metadata { get; init; } = new Dictionary<string, string>();
}

/// <summary>视频下载结果</summary>
public sealed class VideoDownloadResult
{
    /// <summary>是否成功</summary>
    public bool IsSuccess { get; init; }

    /// <summary>错误消息</summary>
    public string? ErrorMessage { get; init; }

    /// <summary>输出文件路径</summary>
    public string? OutputPath { get; init; }

    /// <summary>文件大小（字节）</summary>
    public long FileSize { get; init; }

    /// <summary>视频元信息</summary>
    public VideoInfo? VideoInfo { get; init; }

    /// <summary>下载耗时</summary>
    public TimeSpan Elapsed { get; init; }

    /// <summary>是否来自断点续传</summary>
    public bool Resumed { get; init; }

    /// <summary>创建成功结果</summary>
    public static VideoDownloadResult Ok(string outputPath, long fileSize, VideoInfo? info, TimeSpan elapsed, bool resumed = false)
        => new()
        {
            IsSuccess = true,
            OutputPath = outputPath,
            FileSize = fileSize,
            VideoInfo = info,
            Elapsed = elapsed,
            Resumed = resumed
        };

    /// <summary>创建失败结果</summary>
    public static VideoDownloadResult Fail(string message)
        => new() { IsSuccess = false, ErrorMessage = message };
}
