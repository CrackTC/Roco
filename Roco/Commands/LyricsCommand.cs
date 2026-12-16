using AssetsTools.NET;
using AssetsTools.NET.Extra;

namespace Roco.Commands;

/// <summary>
/// 歌词转 ParaTranz CSV：scrobj_&lt;歌&gt;.unity3d 里 Imas.Live.ScenarioScrObj / NoteScrObj 的 scenario 行中，
/// type 为 11 的行的 str 是歌词。每个包写一个 --output 下的 &lt;包名&gt;_lyrics.gtx.csv，key 是
/// lyric_&lt;包名&gt;_&lt;序号&gt;（从 000 起，三位补零），和 ParaTranz 上已有的歌词文件一样。
/// </summary>
internal static class LyricsCommand
{
    const int LyricsType = 11;

    /// <summary>type 11 里混进来的贴图 id，不是文本。</summary>
    const string SkipPrefix = "ci_";

    public const string CsvSuffix = "_lyrics.gtx.csv";

    /// <summary>有包读不了时返回 1。没有歌词的包不写 CSV，报告里 Files 为空、Error 为 null。</summary>
    public static int Run(IReadOnlyList<string> bundles, string outputPath, string? reportPath)
    {
        Directory.CreateDirectory(outputPath);
        var report = new Dictionary<string, TextBundleReport>(StringComparer.Ordinal);
        var failed = 0;
        var empty = 0;
        foreach (var bundle in bundles)
        {
            var bundleName = Path.GetFileName(bundle);
            try
            {
                var lyrics = Extract(bundle);
                if (lyrics.Count == 0)
                {
                    empty++;
                    report[bundleName] = new TextBundleReport([], null, null);
                    Console.WriteLine($"没有歌词：{bundleName}");
                    continue;
                }

                var logicalName = DecryptCommand.LogicalName(bundle);
                var rows = lyrics.Select((text, number) => ($"lyric_{logicalName}_{number:D3}", text)).ToList();
                var csvName = logicalName + CsvSuffix;
                ParaTranzCsv.Write(Path.Combine(outputPath, csvName), rows);
                report[bundleName] = new TextBundleReport([new CsvFileReport(csvName, rows.Count)], null, null);
                Console.WriteLine($"转换完成：{bundleName} -> {csvName}（{rows.Count} 行）");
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

        Console.WriteLine($"共 {bundles.Count} 个包，有歌词 {bundles.Count - failed - empty}，没有歌词 {empty}，失败 {failed}");
        return failed == 0 ? 0 : 1;
    }

    /// <summary>
    /// 按对象在包里的顺序、行在 scenario 里的顺序取歌词：去掉首尾空白，跳过空串和 ci_ 开头的贴图 id。
    /// 读不出字段的 MonoBehaviour（没有可用的 TypeTree）跳过。
    /// </summary>
    public static List<string> Extract(string bundlePath)
    {
        var lyrics = new List<string>();
        var manager = new AssetsManager();
        try
        {
            using var stream = File.OpenRead(bundlePath);
            var bundleInst = manager.LoadBundleFile(stream, true);
            var directories = bundleInst.file.BlockAndDirInfo.DirectoryInfos;
            for (var index = 0; index < directories.Count; index++)
            {
                if (!directories[index].IsSerialized)
                    continue;

                var fileInst = manager.LoadAssetsFileFromBundle(bundleInst, index, false);
                foreach (var info in fileInst.file.GetAssetsOfType(AssetClassID.MonoBehaviour))
                {
                    AssetTypeValueField baseField;
                    try
                    {
                        baseField = manager.GetBaseField(fileInst, info);
                    }
                    catch
                    {
                        continue;
                    }

                    var scenario = baseField["scenario"];
                    if (scenario.IsDummy || scenario["Array"].IsDummy)
                        continue;

                    foreach (var row in scenario["Array"].Children)
                    {
                        var type = row["type"];
                        var text = row["str"];
                        if (type.IsDummy || text.IsDummy || type.AsInt != LyricsType)
                            continue;

                        var line = ParaTranzCsv.Strip(text.AsString);
                        if (line.Length == 0 || line.StartsWith(SkipPrefix, StringComparison.Ordinal))
                            continue;
                        lyrics.Add(line);
                    }
                }
            }
        }
        finally
        {
            manager.UnloadAll(true);
        }

        return lyrics;
    }
}
