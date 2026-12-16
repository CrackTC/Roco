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
    public static int Run(IReadOnlyList<string> bundles, string outputPath, string? reportPath) =>
        ParaTranzCsv.ConvertTextAssets(bundles, outputPath, reportPath, true, Parse);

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
}
