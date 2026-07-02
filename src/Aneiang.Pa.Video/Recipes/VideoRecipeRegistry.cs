using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Aneiang.Pa.Abstractions.Video;

namespace Aneiang.Pa.Video.Recipes;

/// <summary>视频 Recipe 注册表（线程安全）</summary>
public sealed class VideoRecipeRegistry
{
    private readonly ConcurrentDictionary<string, VideoRecipe> _recipes
        = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>注册一个 Recipe</summary>
    public void Register(VideoRecipe recipe)
    {
        _recipes[recipe.Name] = recipe;
    }

    /// <summary>批量注册</summary>
    public void Register(IEnumerable<VideoRecipe> recipes)
    {
        foreach (var r in recipes)
            _recipes[r.Name] = r;
    }

    /// <summary>查找 Recipe</summary>
    public VideoRecipe? Find(string name) =>
        _recipes.TryGetValue(name, out var r) ? r : null;

    /// <summary>列出所有 Recipe</summary>
    public IReadOnlyList<VideoRecipe> All() =>
        _recipes.Values.OrderBy(r => r.Name).ToList();

    /// <summary>Recipe 数量</summary>
    public int Count => _recipes.Count;
}
