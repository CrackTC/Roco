using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Roco;

/// <summary>
/// ParaTranz 的源文件 CSV：每行 key,original,translation,note（后两列留空），UTF-8 带 BOM，CRLF 换行，
/// 只有含逗号、引号或换行的字段才加引号（和 Python csv 模块的 QUOTE_MINIMAL 一样），这样和 ParaTranz 上已有的文件一致。
/// </summary>
internal static class ParaTranzCsv
{
    static readonly byte[] Bom = [0xEF, 0xBB, 0xBF];

    public static void Write(string path, IReadOnlyList<(string Key, string Original)> rows)
    {
        var builder = new StringBuilder();
        foreach (var (key, original) in rows)
        {
            builder.Append(Quote(key)).Append(',').Append(Quote(original)).Append(",,\r\n");
        }

        using var stream = File.Create(path);
        stream.Write(Bom);
        stream.Write(Encoding.UTF8.GetBytes(builder.ToString()));
    }

    static string Quote(string field) =>
        field.AsSpan().IndexOfAny(",\"\r\n") >= 0 ? "\"" + field.Replace("\"", "\"\"") + "\"" : field;

    /// <summary>
    /// 去掉首尾空白，空白的范围和 Python 的 str.strip() 一样：.NET 的空白再加上 U+001C..U+001F，
    /// 以免同一段文本两边切出来的 key 或原文不一样。
    /// </summary>
    public static string Strip(string text)
    {
        var start = 0;
        var end = text.Length;
        while (start < end && IsPythonSpace(text[start]))
            start++;
        while (end > start && IsPythonSpace(text[end - 1]))
            end--;
        return text[start..end];
    }

    static bool IsPythonSpace(char c) => char.IsWhiteSpace(c) || c is >= '\x1c' and <= '\x1f';
}

/// <summary>gtx / lyrics 的报告里一个 CSV：文件名和行数。</summary>
internal sealed record CsvFileReport(string Name, int Rows);

/// <summary>
/// gtx / lyrics 的报告里一个 bundle：写出的 CSV；TextHash 是解密出的全部 TextAsset 依次拼起来的 SHA-256
/// （只有 gtx 有）；Error 不是 null 时这个包失败了，Files 为空。
/// </summary>
internal sealed record TextBundleReport(List<CsvFileReport> Files, string? TextHash, string? Error);

[JsonSerializable(typeof(Dictionary<string, TextBundleReport>))]
internal partial class TextReportJsonContext : JsonSerializerContext
{
    /// <summary>缩进、中文不转义，方便人看；调用方按 JSON 读，两种都一样。</summary>
    public static TextReportJsonContext Readable { get; } = new(new JsonSerializerOptions
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });

    /// <summary>报告按 bundle 文件名记（index 的 key），顺序和命令行里给的顺序一样。</summary>
    public static void Write(string path, Dictionary<string, TextBundleReport> report)
    {
        using var stream = File.Create(path);
        JsonSerializer.Serialize(stream, report, Readable.DictionaryStringTextBundleReport);
    }
}
