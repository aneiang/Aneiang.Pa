using System;
using System.Threading;
using System.Threading.Tasks;

namespace Aneiang.Pa.Abstractions.Video;

/// <summary>视频下载器接口</summary>
public interface IVideoDownloader
{
    /// <summary>下载视频</summary>
    Task<VideoDownloadResult> DownloadAsync(
        string url,
        VideoDownloadOptions options,
        IProgress<VideoDownloadProgress>? progress = null,
        CancellationToken ct = default);
}
