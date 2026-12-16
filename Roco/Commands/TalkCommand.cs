using System.Text.Json;

namespace Roco.Commands;

/// <summary>
/// TALK PARTY 转 ParaTranz CSV：event_unit_talk_&lt;id&gt;.unity3d 里的 TextAsset 是没有加密的 JSON，
/// {"commands": [{"command", "idol", "text", ...}, ...]}，台词、标题（command 4）、大字/小字都在 text 里。
/// 每个 TextAsset 写成 --output 下的 &lt;TextAsset 名&gt;.csv（如 event_unit_talk_876.csv）。
/// </summary>
internal static class TalkCommand
{
    /// <summary>有包读不了或者不是 TALK PARTY 的 JSON 时返回 1；失败的包不写 CSV，原因记在报告里。</summary>
    public static int Run(IReadOnlyList<string> bundles, string outputPath, string? reportPath) =>
        ParaTranzCsv.ConvertTextAssets(bundles, outputPath, reportPath, false, Parse);

    /// <summary>
    /// 每个 text 非空的命令一行：去掉首尾空白（同 gtx），key 是 &lt;TextAsset 名&gt;_&lt;它在 commands 里的序号&gt;
    /// （从 000 起，三位补零）。不用命令的 label：有 37 个 talk 的 label 有重复。
    /// </summary>
    public static List<(string Key, string Original)> Parse(string name, byte[] data)
    {
        var json = data.AsMemory();
        if (json.Span.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
            json = json[3..];

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"{name} 不是 JSON：{ex.Message}", ex);
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("commands", out var commands)
                || commands.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidDataException($"{name} 里没有 commands 数组，不是 TALK PARTY 的 JSON");
            }

            var rows = new List<(string Key, string Original)>();
            var position = 0;
            foreach (var command in commands.EnumerateArray())
            {
                if (command.ValueKind == JsonValueKind.Object
                    && command.TryGetProperty("text", out var text)
                    && text.ValueKind == JsonValueKind.String)
                {
                    var line = ParaTranzCsv.Strip(text.GetString()!);
                    if (line.Length > 0)
                        rows.Add(($"{name}_{position:D3}", line));
                }

                position++;
            }

            return rows;
        }
    }
}
