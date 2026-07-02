using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Aneiang.Pa.Abstractions.Video;
using Aneiang.Pa.Video.Recipes;

namespace Aneiang.Pa.Video;

/// <summary>视频爬取静态门面，YAML Recipe 驱动</summary>
public static class PaVideo
{
    private static readonly Lazy<VideoRecipeRegistry> _registry = new(() =>
    {
        var reg = new VideoRecipeRegistry();
        reg.Register(VideoYamlRecipeProvider.FromEmbeddedResources(typeof(PaVideo).Assembly));
        return reg;
    });

    private static readonly Lazy<VideoRecipeExecutor> _executor = new(() => new VideoRecipeExecutor());

    /// <summary>全局 Recipe 注册表</summary>
    public static VideoRecipeRegistry Registry => _registry.Value;

    /// <summary>从 Recipe 源下载视频</summary>
    public static VideoSource Source(string name) => new(name);

    /// <summary>从直链 URL 下载视频</summary>
    public static VideoSource FromUrl(string url) => new(url);

    /// <summary>从外部 YAML 文件夹加载视频 Recipe</summary>
    public static void LoadRecipesFromFolder(string folder)
    {
        Registry.Register(VideoYamlRecipeProvider.FromFolder(folder));
    }

    /// <summary>列出所有已注册的视频 Recipe</summary>
    public static IReadOnlyList<VideoRecipe> ListRecipes() => Registry.All();
}
