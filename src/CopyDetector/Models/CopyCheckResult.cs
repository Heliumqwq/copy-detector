namespace CopyDetector.Models;

/// <summary>一次 Ctrl+C 之后的剪贴板检测结果。</summary>
public sealed record CopyCheckResult(bool Success, string Subtitle)
{
    public static CopyCheckResult Failed() =>
        new(false, "没有选中内容，或者这个程序不允许复制");
}
