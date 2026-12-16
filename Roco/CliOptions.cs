using System.CommandLine;
using Roco.Commands;

namespace Roco;

/// <summary>命令行：全局的 --index，每个命令和它自己的参数、选项。用法说明由 System.CommandLine 按这里的描述生成。</summary>
internal static class CliOptions
{
    public static RootCommand Build()
    {
        // --index 有几个命令要用（encrypt 查 bundle、update-index、download-all、download），放在根上，命令前后都能写
        var index = new Option<string>("--index")
        {
            Description = "index.json 的路径",
            HelpName = "路径",
            DefaultValueFactory = _ => "index.json",
            Recursive = true,
        };

        var root = new RootCommand("MLTD 资源 bundle 工具：更新资源 index，解密/加密 bundle 里的 TextAsset，下载全部资源并转换成 WebGL 包，"
            + "下载指定资源并把文本、歌词转成 ParaTranz CSV");
        root.Options.Add(index);
        root.Subcommands.Add(Decrypt());
        root.Subcommands.Add(Encrypt(index));
        root.Subcommands.Add(UpdateIndex(index));
        root.Subcommands.Add(DownloadAll(index));
        root.Subcommands.Add(Download(index));
        root.Subcommands.Add(Gtx());
        root.Subcommands.Add(Talk());
        root.Subcommands.Add(Lyrics());
        return root;
    }

    // download、gtx、talk、lyrics 是给 ocoR 这样的程序调用的：有资源失败或者出错时退出码是 1（老命令出错时一直是 0）
    static int Checked(Func<int> run)
    {
        try
        {
            return run();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"执行失败：{ex.Message}");
            return 1;
        }
    }

    static Option<string> Output(string description) => new("--output")
    {
        Description = description,
        HelpName = "目录",
        Required = true,
    };

    static Option<string?> Report() => new("--report")
    {
        Description = "把每个包的结果写成 JSON：{\"<bundle 文件名>\": {\"Files\": [{\"Name\", \"Rows\"}], \"TextHash\", \"Error\"}}",
        HelpName = "路径",
    };

    static Argument<string[]> Bundles() => new("bundles")
    {
        Description = "bundle 文件路径；很多时可以一行一个写在文件里，用 @文件 传入",
        Arity = ArgumentArity.OneOrMore,
    };

    static Command Download(Option<string> index)
    {
        var names = new Argument<string[]>("names")
        {
            Description = "要下载的资源，写 index 的 key（如 cd_jp.gtx.unity3d）；很多时可以一行一个写在文件里，用 @文件 传入",
            Arity = ArgumentArity.OneOrMore,
        };
        var output = Output("下载目录，文件名就是 key；已有和 index 一样大的同名文件就跳过");
        var concurrency = new Option<int>("--concurrency")
        {
            Description = "同时下载的个数",
            HelpName = "个数",
            DefaultValueFactory = _ => 8,
        };
        concurrency.Validators.Add(result =>
        {
            if (result.GetValueOrDefault<int>() < 1)
                result.AddError($"--concurrency 需要一个正整数，收到：{result.GetValueOrDefault<int>()}");
        });

        var command = new Command("download", "按 --index 下载指定的资源（不转换），有资源不在 index 里或下载失败时退出码为 1")
        {
            names,
            output,
            concurrency,
        };
        command.SetAction(result => Checked(() => DownloadCommand.Run(
            result.GetRequiredValue(index),
            result.GetRequiredValue(names),
            result.GetRequiredValue(output),
            result.GetValue(concurrency))));
        return command;
    }

    static Command Gtx()
    {
        var bundles = Bundles();
        var output = Output("CSV 的输出目录");
        var report = Report();
        var command = new Command("gtx",
            "解密 *.gtx.unity3d 里的文本，每个 TextAsset 写成一个 ParaTranz CSV（<TextAsset 名>.csv，名字同 decrypt）；"
            + "报告的 TextHash 是全部明文依次拼起来的 SHA-256。有包失败时退出码为 1")
        {
            bundles,
            output,
            report,
        };
        command.SetAction(result => Checked(() => GtxCommand.Run(
            result.GetRequiredValue(bundles), result.GetRequiredValue(output), result.GetValue(report))));
        return command;
    }

    static Command Talk()
    {
        var bundles = Bundles();
        var output = Output("CSV 的输出目录");
        var report = Report();
        var command = new Command("talk",
            "取 event_unit_talk_*.unity3d（TALK PARTY）里的台词和标题，每个 TextAsset 写成一个 ParaTranz CSV（<TextAsset 名>.csv，"
            + "key 为 <TextAsset 名>_<命令的三位序号>）；报告的 TextHash 是 JSON 原文的 SHA-256。有包失败时退出码为 1")
        {
            bundles,
            output,
            report,
        };
        command.SetAction(result => Checked(() => TalkCommand.Run(
            result.GetRequiredValue(bundles), result.GetRequiredValue(output), result.GetValue(report))));
        return command;
    }

    static Command Lyrics()
    {
        var bundles = Bundles();
        var output = Output("CSV 的输出目录");
        var report = Report();
        var command = new Command("lyrics",
            "取 scrobj_*.unity3d 里的歌词，每个包写成一个 ParaTranz CSV（<包名>_lyrics.gtx.csv，key 为 lyric_<包名>_<三位序号>），"
            + "没有歌词的包不写。有包读不了时退出码为 1")
        {
            bundles,
            output,
            report,
        };
        command.SetAction(result => Checked(() => LyricsCommand.Run(
            result.GetRequiredValue(bundles), result.GetRequiredValue(output), result.GetValue(report))));
        return command;
    }

    static Command Decrypt()
    {
        var bundle = new Argument<string>("bundle") { Description = "bundle 文件路径" };
        var command = new Command("decrypt",
            "把 bundle 里每个 TextAsset 解密后写到 bundle 旁边，文件名是 bundle 名去掉 .unity3d（多个 TextAsset 时之后的加 _<path id>）")
        {
            bundle,
        };
        command.SetAction(result => DecryptCommand.Run(result.GetRequiredValue(bundle)));
        return command;
    }

    static Command Encrypt(Option<string> index)
    {
        var source = new Argument<string>("source") { Description = "要 patch 进 bundle 的源文件" };
        var bundle = new Argument<string?>("bundle")
        {
            Description = "要 patch 的 bundle；留空时交互终端里会问，再留空（或 stdin 被重定向）就按源文件名从资源服务器下载",
            Arity = ArgumentArity.ZeroOrOne,
        };
        var command = new Command("encrypt", "把源文件加密后写进 bundle 里的 TextAsset，原 bundle 备份为 .bak")
        {
            source,
            bundle,
        };
        command.SetAction(result =>
            EncryptCommand.Run(result.GetRequiredValue(index), result.GetRequiredValue(source), result.GetValue(bundle)));
        return command;
    }

    static Command UpdateIndex(Option<string> index)
    {
        var command = new Command("update-index", "从资源服务器取最新的资源 index，写到 --index");
        command.SetAction(result =>
        {
            UpdateIndexCommand.Run(result.GetRequiredValue(index));
            Console.WriteLine("资源 index 的 update finished 的说");
        });
        return command;
    }

    static Command DownloadAll(Option<string> index)
    {
        var download = new Option<string>("--download")
        {
            Description = "未转换包的下载目录",
            HelpName = "目录",
            DefaultValueFactory = _ => "downloads",
        };
        var converted = new Option<string>("--converted")
        {
            Description = "已转换包的输出目录；每下载完成/跳过一个包就转换成 WebGL 包放进去，"
                + "该目录下已有通过校验、不比源包旧的同名包则跳过转换",
            HelpName = "目录",
            Required = true,
        };
        var limit = new Option<int>("--limit")
        {
            Description = "只处理前 N 个资源，用于小批量试跑（0 即全部）",
            HelpName = "个数",
        };
        limit.Validators.Add(result =>
        {
            if (result.GetValueOrDefault<int>() < 0)
                result.AddError($"--limit 需要一个非负整数，收到：{result.GetValueOrDefault<int>()}");
        });
        var deleteSource = new Option<bool>("--delete-source")
        {
            Description = "包转换成功后删除 --download 里转换前的源包；下次运行 hash 没变就直接跳过下载和转换，"
                + "hash 变了才重新下载、重新转换",
        };

        var command = new Command("download-all", "下载 index 里的全部资源，逐个转换成 WebGL 包")
        {
            download,
            converted,
            limit,
            deleteSource,
        };
        command.SetAction(result =>
        {
            var options = new DownloadAllOptions(
                result.GetRequiredValue(index),
                result.GetRequiredValue(download),
                result.GetRequiredValue(converted),
                result.GetValue(limit),
                result.GetValue(deleteSource));
            if (DownloadAllCommand.Run(options))
                Console.WriteLine("全部资源 download finished 的说");
        });
        return command;
    }
}

/// <summary>download-all 的选项。</summary>
internal sealed record DownloadAllOptions(
    string IndexPath,
    string DownloadPath,
    string ConvertedPath,
    int Limit,
    bool DeleteSource);
