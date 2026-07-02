using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Aneiang.Pa.Abstractions.Video;

namespace Aneiang.Pa.Video;

/// <summary>视频下载 Fluent API</summary>
public sealed class VideoSource
{
    private readonly string _input;
    private readonly bool _isUrl;
    private VideoDownloadOptions _options = null!;
    private IProgress<VideoDownloadProgress>? _progress;
    private readonly Dictionary<string, object?> _variables = new();
    private bool _optionsSet;

    internal VideoSource(string input)
    {
        _input = input;
        _isUrl = input.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
              || input.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
    }

    private VideoDownloadOptions Options => _optionsSet
        ? _options
        : (_options = new VideoDownloadOptions());

    /// <summary>设置输出目录</summary>
    public VideoSource WithOutput(string directory)
    {
        var o = Options;
        _options = new VideoDownloadOptions
        {
            OutputDirectory = directory,
            FileName = o.FileName,
            EnableResume = o.EnableResume,
            TimeoutSeconds = o.TimeoutSeconds,
            UserAgent = o.UserAgent,
            Referer = o.Referer,
            ProxyUrl = o.ProxyUrl
        };
        _optionsSet = true;
        return this;
    }

    /// <summary>设置输出文件名（含扩展名）</summary>
    public VideoSource WithFileName(string fileName)
    {
        var o = Options;
        _options = new VideoDownloadOptions
        {
            OutputDirectory = o.OutputDirectory,
            FileName = fileName,
            EnableResume = o.EnableResume,
            TimeoutSeconds = o.TimeoutSeconds,
            UserAgent = o.UserAgent,
            Referer = o.Referer,
            ProxyUrl = o.ProxyUrl
        };
        _optionsSet = true;
        return this;
    }

    /// <summary>禁用断点续传</summary>
    public VideoSource NoResume()
    {
        var o = Options;
        _options = new VideoDownloadOptions
        {
            OutputDirectory = o.OutputDirectory,
            FileName = o.FileName,
            EnableResume = false,
            TimeoutSeconds = o.TimeoutSeconds,
            UserAgent = o.UserAgent,
            Referer = o.Referer,
            ProxyUrl = o.ProxyUrl
        };
        _optionsSet = true;
        return this;
    }

    /// <summary>设置进度回调</summary>
    public VideoSource OnProgress(IProgress<VideoDownloadProgress> progress)
    {
        _progress = progress;
        return this;
    }

    /// <summary>传递变量（如 bvid, cid 等）</summary>
    public VideoSource With(string key, object value)
    {
        _variables[key] = value;
        return this;
    }

    /// <summary>只获取视频信息（不下载）</summary>
    public async Task<VideoInfo?> GetInfoAsync(CancellationToken ct = default)
    {
        if (_isUrl) return null;

        var recipe = PaVideo.Registry.Find(_input);
        if (recipe == null)
            throw new InvalidOperationException($"未找到视频 Recipe '{_input}'。已注册: {string.Join(", ", PaVideo.ListRecipes())}");

        return await new VideoRecipeExecutor().GetInfoAsync(recipe, _variables, ct);
    }

    /// <summary>下载视频</summary>
    public async Task<VideoDownloadResult> DownloadAsync(CancellationToken ct = default)
    {
        if (_isUrl)
        {
            var downloader = new HttpVideoDownloader();
            return await downloader.DownloadAsync(_input, Options, _progress, ct);
        }

        var recipe = PaVideo.Registry.Find(_input);
        if (recipe == null)
            return VideoDownloadResult.Fail($"未找到视频 Recipe '{_input}'。可用: {string.Join(", ", PaVideo.ListRecipes())}");

        return await new VideoRecipeExecutor().DownloadAsync(recipe, _variables, Options, _progress, ct);
    }
}
