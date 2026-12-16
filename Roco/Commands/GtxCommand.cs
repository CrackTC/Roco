using System.Security.Cryptography;
using System.Text;

namespace Roco.Commands;

/// <summary>
/// gtx 转 ParaTranz CSV：解密 bundle 里的每个 TextAsset（名字同 <see cref="DecryptCommand.DecryptBundle"/>），
/// 把 gtx 文本按条目拆开，写成 --output 下的 &lt;TextAsset 名&gt;.csv（如 cd_jp.gtx.csv）。
/// </summary>
internal static class GtxCommand
{
    static readonly UTF8Encoding StrictUtf8 = new(false, true);

    /// <summary>有包解密或转换失败时返回 1；失败的包不写 CSV，原因记在报告里。</summary>
    public static int Run(IReadOnlyList<string> bundles, string outputPath, string? reportPath)
    {
        Directory.CreateDirectory(outputPath);
        var report = new Dictionary<string, TextBundleReport>(StringComparer.Ordinal);
        var failed = 0;
        foreach (var bundle in bundles)
        {
            var bundleName = Path.GetFileName(bundle);
            try
            {
                var texts = DecryptCommand.DecryptBundle(bundle);
                if (texts.Count == 0)
                    throw new InvalidDataException("bundle 中没有 TextAsset");

                // 先全部解析完，有一个 TextAsset 不是 UTF-8 就整个包失败，不留下一半的 CSV
                var parsed = texts.Select(text => (text.Name, Rows: Parse(text.Name, text.Data))).ToList();
                var files = new List<CsvFileReport>();
                foreach (var (name, rows) in parsed)
                {
                    var csvName = name + ".csv";
                    ParaTranzCsv.Write(Path.Combine(outputPath, csvName), rows);
                    files.Add(new CsvFileReport(csvName, rows.Count));
                }

                report[bundleName] = new TextBundleReport(files, TextHash(texts), null);
                Console.WriteLine($"转换完成：{bundleName} -> {string.Join(", ", files.Select(file => $"{file.Name}（{file.Rows} 行）"))}");
            }
            catch (Exception ex)
            {
                failed++;
                report[bundleName] = new TextBundleReport([], null, ex.Message);
                Console.WriteLine($"转换失败：{bundleName}：{ex.Message}");
            }
        }

        if (reportPath is not null)
            TextReportJsonContext.Write(reportPath, report);

        Console.WriteLine($"共 {bundles.Count} 个包，转换 {bundles.Count - failed}，失败 {failed}");
        return failed == 0 ? 0 : 1;
    }

    /// <summary>
    /// gtx 是 key^原文|key^原文|... 的 UTF-8 文本：按 | 拆成条目，去掉首尾空白，跳过空条目和没有 ^ 的条目，
    /// 在第一个 ^ 处分成 key 和原文，两边再各去一次首尾空白。原文里的 ^ 和 | 在 gtx 里本来就转义成了 &lt;c&gt; 和 &lt;s&gt;。
    /// </summary>
    public static List<(string Key, string Original)> Parse(string name, byte[] data)
    {
        string text;
        try
        {
            text = StrictUtf8.GetString(data);
        }
        catch (DecoderFallbackException ex)
        {
            throw new InvalidDataException($"{name} 不是 UTF-8：{ex.Message}", ex);
        }

        var rows = new List<(string Key, string Original)>();
        foreach (var part in text.Split('|'))
        {
            var entry = ParaTranzCsv.Strip(part);
            var separator = entry.IndexOf('^');
            if (separator < 0)
                continue;
            rows.Add((ParaTranzCsv.Strip(entry[..separator]), ParaTranzCsv.Strip(entry[(separator + 1)..])));
        }

        return rows;
    }

    /// <summary>全部 TextAsset 的明文依次拼起来的 SHA-256（小写十六进制），调用方可以拿它判断文本变没变。</summary>
    static string TextHash(List<(string Name, byte[] Data)> texts)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var (_, data) in texts)
            sha.AppendData(data);
        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }
}
