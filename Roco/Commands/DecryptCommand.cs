using AssetsTools.NET;
using AssetsTools.NET.Extra;

namespace Roco.Commands;

/// <summary>
/// 解密：把 bundle 里每个 TextAsset 的 m_Script 用固定密钥解出来，写到 bundle 旁边。
/// </summary>
internal static class DecryptCommand
{
    const string BundleExtension = ".unity3d";

    public static void Run(CommandContext context, List<string> args)
    {
        if (args.Count < 2)
        {
            Console.WriteLine("使用方法：decrypt <bundle文件路径>");
            return;
        }

        var filePath = args[1];
        if (!File.Exists(filePath))
        {
            Console.WriteLine("文件 not exist 的说");
            return;
        }

        var texts = DecryptBundle(filePath);
        if (texts.Count == 0)
        {
            Console.WriteLine("bundle 中没有 TextAsset 的说");
            return;
        }

        var directory = Path.GetDirectoryName(Path.GetFullPath(filePath))!;
        foreach (var (name, data) in texts)
        {
            var outputPath = Path.Combine(directory, name);
            if (string.Equals(Path.GetFullPath(outputPath), Path.GetFullPath(filePath), StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine($"解密结果 {name} 会覆盖 bundle 本身，没有写入");
                continue;
            }

            File.WriteAllBytes(outputPath, data);
            Console.WriteLine($"解密完成：{name}");
        }
    }

    /// <summary>
    /// 解出 bundle 里所有序列化文件中的每个 TextAsset，按它们在 bundle 里的顺序返回（名字, 明文）。
    /// 名字以 index 里的逻辑名为准，即 bundle 文件名去掉 .unity3d，不用 TextAsset 的 m_Name：有的 m_Name
    /// 大小写和 index 的 key 不一样，而 index 的 key 才是 encrypt 查 bundle、ParaTranz 上文件名用的名字。
    /// 第一个 TextAsset 就用逻辑名，之后的在后面加 _&lt;path id&gt;。
    /// </summary>
    public static List<(string Name, byte[] Data)> DecryptBundle(string bundlePath)
    {
        var fileName = Path.GetFileName(bundlePath);
        var logicalName = fileName.EndsWith(BundleExtension, StringComparison.OrdinalIgnoreCase)
            ? fileName[..^BundleExtension.Length]
            : Path.GetFileNameWithoutExtension(fileName);

        var texts = new List<(string Name, byte[] Data)>();
        var manager = new AssetsManager();
        try
        {
            using var stream = File.OpenRead(bundlePath);
            var bundleInst = manager.LoadBundleFile(stream, true);
            var directories = bundleInst.file.BlockAndDirInfo.DirectoryInfos;
            for (var index = 0; index < directories.Count; index++)
            {
                // .resS 这类非序列化文件里没有对象
                if (!directories[index].IsSerialized)
                    continue;

                var fileInst = manager.LoadAssetsFileFromBundle(bundleInst, index, false);
                foreach (var textInfo in fileInst.file.GetAssetsOfType(AssetClassID.TextAsset))
                {
                    var textBase = manager.GetBaseField(fileInst, textInfo);
                    var data = BundleCrypto.DecryptText(textBase["m_Script"].AsByteArray);
                    var name = texts.Count == 0 ? logicalName : $"{logicalName}_{textInfo.PathId}";
                    texts.Add((name, data));
                }
            }
        }
        finally
        {
            manager.UnloadAll(true);
        }

        return texts;
    }
}
