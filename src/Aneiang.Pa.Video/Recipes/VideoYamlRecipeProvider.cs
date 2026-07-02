using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Aneiang.Pa.Abstractions.Video;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace Aneiang.Pa.Video.Recipes;

/// <summary>YAML Video Recipe 提供器</summary>
public sealed class VideoYamlRecipeProvider
{
    private static readonly IDeserializer Deserializer = new DeserializerBuilder()
        .WithNamingConvention(UnderscoredNamingConvention.Instance)
        .IgnoreUnmatchedProperties()
        .Build();

    /// <summary>从文件夹加载</summary>
    public static IEnumerable<VideoRecipe> FromFolder(string folder)
    {
        if (!Directory.Exists(folder))
            return Enumerable.Empty<VideoRecipe>();

        return Directory.EnumerateFiles(folder, "*.video.yaml", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(folder, "*.video.yml", SearchOption.AllDirectories))
            .Select(f => Parse(File.ReadAllText(f), f))
            .Where(r => r != null)!;
    }

    /// <summary>从嵌入资源加载</summary>
    public static IEnumerable<VideoRecipe> FromEmbeddedResources(Assembly assembly)
    {
        var list = new List<VideoRecipe>();
        foreach (var name in assembly.GetManifestResourceNames())
        {
            if (!name.EndsWith(".video.yaml", StringComparison.OrdinalIgnoreCase)
                && !name.EndsWith(".video.yml", StringComparison.OrdinalIgnoreCase))
                continue;

            using var s = assembly.GetManifestResourceStream(name);
            if (s == null) continue;
            using var r = new StreamReader(s);
            var recipe = Parse(r.ReadToEnd(), name);
            if (recipe != null) list.Add(recipe);
        }
        return list;
    }

    private static VideoRecipe? Parse(string yaml, string origin)
    {
        try
        {
            var dto = Deserializer.Deserialize<VideoRecipeDto>(yaml);
            return dto?.ToRecipe();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[VideoYamlRecipeProvider] 解析失败 {origin}: {ex.Message}");
            return null;
        }
    }
}

/// <summary>YAML 反序列化 DTO</summary>
internal sealed class VideoRecipeDto
{
    public string? Name { get; set; }
    public string? Category { get; set; }
    public string? DisplayName { get; set; }
    public VideoInfoFetchDto? Info { get; set; }
    public Dictionary<string, string>? Parse { get; set; }
    public VideoStreamDto? Stream { get; set; }
    public VideoDownloadDto? Download { get; set; }

    public VideoRecipe? ToRecipe()
    {
        if (string.IsNullOrWhiteSpace(Name)) return null;

        return new VideoRecipe
        {
            Name = Name!,
            Category = Category,
            DisplayName = DisplayName ?? Name,
            InfoFetch = new VideoFetchSpec
            {
                Method = Info?.Method ?? "GET",
                Url = Info?.Url ?? string.Empty,
                Headers = Info?.Headers ?? new Dictionary<string, string>()
            },
            InfoFields = Parse ?? new Dictionary<string, string>(),
            Stream = Stream?.ToSpec(),
            Download = Download?.ToSpec() ?? new VideoDownloadSpec()
        };
    }
}

internal sealed class VideoInfoFetchDto
{
    public string? Method { get; set; }
    public string? Url { get; set; }
    public Dictionary<string, string>? Headers { get; set; }
}

internal sealed class VideoStreamDto
{
    public string? Url { get; set; }
    public string? DownloadUrl { get; set; }
    public string? DownloadUrlTemplate { get; set; }
    public Dictionary<string, string>? Parse { get; set; }

    public VideoStreamSpec ToSpec() => new()
    {
        Url = Url ?? string.Empty,
        DownloadUrlPath = DownloadUrl ?? string.Empty,
        DownloadUrlTemplate = DownloadUrlTemplate ?? string.Empty,
        ParseFields = Parse ?? new Dictionary<string, string>()
    };
}

internal sealed class VideoDownloadDto
{
    public string? OutputDir { get; set; }
    public string? FileName { get; set; }
    public bool? Resume { get; set; }

    public VideoDownloadSpec ToSpec() => new()
    {
        OutputDir = OutputDir ?? "./downloads",
        FileName = FileName ?? "{title}.mp4",
        Resume = Resume ?? true
    };
}
