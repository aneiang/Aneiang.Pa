using System.Threading;
using System.Threading.Tasks;

namespace Aneiang.Pa.Abstractions.Video;

/// <summary>视频信息提取器接口</summary>
public interface IVideoInfoExtractor
{
    /// <summary>支持的平台标识</summary>
    string Platform { get; }

    /// <summary>能否处理该输入</summary>
    bool CanHandle(string input);

    /// <summary>提取视频元信息（含播放地址）</summary>
    Task<VideoInfo> ExtractAsync(string input, CancellationToken ct = default);
}
