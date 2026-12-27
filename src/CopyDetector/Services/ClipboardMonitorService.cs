using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using CopyDetector.Models;

namespace CopyDetector.Services;

/// <summary>
/// 通过剪贴板序列号判断 Ctrl+C 是否真的写入了剪贴板，并读取内容摘要。
/// 必须在 STA 线程（WPF UI 线程）上调用，因为读取剪贴板使用了 WPF Clipboard。
/// </summary>
public sealed class ClipboardMonitorService
{
    private const int CopyWaitTimeoutMs = 750;
    private const int ReadRetryCount = 6;
    private const int ReadRetryDelayMs = 35;

    [DllImport("user32.dll")]
    private static extern uint GetClipboardSequenceNumber();

    public static uint SequenceNumber => GetClipboardSequenceNumber();

    public async Task<CopyCheckResult> CheckAsync(uint baselineSequence)
    {
        long deadline = Environment.TickCount64 + CopyWaitTimeoutMs;
        bool changed = false;

        while (Environment.TickCount64 < deadline)
        {
            await Task.Delay(24).ConfigureAwait(true);
            if (GetClipboardSequenceNumber() != baselineSequence)
            {
                changed = true;
                break;
            }
        }

        if (!changed)
        {
            return CopyCheckResult.Failed();
        }

        // 给目标程序一点时间把数据格式全部写入剪贴板。
        await Task.Delay(28).ConfigureAwait(true);
        return await ReadClipboardWithRetryAsync().ConfigureAwait(true);
    }

    private static async Task<CopyCheckResult> ReadClipboardWithRetryAsync()
    {
        for (int attempt = 0; attempt < ReadRetryCount; attempt++)
        {
            try
            {
                var data = Clipboard.GetDataObject();
                if (data != null)
                {
                    var result = DescribeData(data);
                    if (result != null)
                    {
                        return result;
                    }
                }
            }
            catch (COMException)
            {
                // 剪贴板被其他进程短暂占用，稍后重试。
            }
            catch (ExternalException)
            {
                // 同上。
            }

            await Task.Delay(ReadRetryDelayMs).ConfigureAwait(true);
        }

        // 序列号已经变化，说明复制确实发生；只是暂时读不到内容。
        return new CopyCheckResult(true, "已复制到剪贴板");
    }

    private static CopyCheckResult? DescribeData(IDataObject data)
    {
        if (data.GetDataPresent(DataFormats.UnicodeText, true) &&
            data.GetData(DataFormats.UnicodeText, true) is string unicodeText &&
            unicodeText.Length > 0)
        {
            return FromText(unicodeText);
        }

        if (data.GetDataPresent(DataFormats.Text, true) &&
            data.GetData(DataFormats.Text, true) is string text &&
            text.Length > 0)
        {
            return FromText(text);
        }

        if (data.GetDataPresent(DataFormats.FileDrop, true) &&
            data.GetData(DataFormats.FileDrop, true) is string[] files &&
            files.Length > 0)
        {
            string first = System.IO.Path.GetFileName(files[0]);
            if (string.IsNullOrEmpty(first))
            {
                first = files[0];
            }

            string subtitle = files.Length == 1
                ? $"已复制 1 个文件 · {first}"
                : $"已复制 {files.Length} 个文件 · {first} 等";
            return new CopyCheckResult(true, Truncate(subtitle, 46));
        }

        if (data.GetDataPresent(DataFormats.Bitmap, true) ||
            data.GetDataPresent("PNG", false) ||
            data.GetDataPresent("image/png", false))
        {
            try
            {
                if (Clipboard.ContainsImage())
                {
                    var image = Clipboard.GetImage();
                    if (image != null)
                    {
                        string dimensions = image.PixelWidth > 0 && image.PixelHeight > 0
                            ? $" · {image.PixelWidth} × {image.PixelHeight}"
                            : string.Empty;
                        return new CopyCheckResult(true, "已复制图片" + dimensions);
                    }
                }
            }
            catch (COMException)
            {
                // 读图片失败时仍然按“图片格式存在”处理。
            }
            catch (ExternalException)
            {
                // 同上。
            }

            return new CopyCheckResult(true, "已复制图片");
        }

        foreach (string format in data.GetFormats(false))
        {
            if (string.IsNullOrWhiteSpace(format))
            {
                continue;
            }

            if (format.Contains("Html", StringComparison.OrdinalIgnoreCase))
            {
                return new CopyCheckResult(true, "已复制富文本内容");
            }

            return new CopyCheckResult(true, "已复制到剪贴板");
        }

        return null;
    }

    private static CopyCheckResult FromText(string text)
    {
        string normalized = string.Join(
            ' ',
            text.Split(new[] { '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries)).Trim();
        if (normalized.Length == 0)
        {
            normalized = text.Trim();
        }

        string countLabel = $"{text.Length} 个字符";
        if (normalized.Length == 0)
        {
            return new CopyCheckResult(true, $"已复制文本 · {countLabel}");
        }

        string preview = normalized.Length > 16 ? normalized[..16] + "…" : normalized;
        return new CopyCheckResult(true, $"“{preview}” · {countLabel}");
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..(maxLength - 1)] + "…";
}
