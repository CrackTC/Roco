# Usage

构建：

```
dotnet build Roco/Roco.csproj
```

之后用 `Roco/bin/Debug/net10.0/Roco.exe` 运行。

```
解密: Roco decrypt <bundle文件路径>
加密: Roco encrypt <要 patch 的源文件> [bundle文件路径] [--index <index路径>]
更新资源 index: Roco update-index [--index <index路径>]
下载全部资源:   Roco download-all --converted <已转换包目录> [--download <下载目录>] [--limit <个数>] [--delete-source] [--index <index路径>]
下载指定资源:   Roco download <资源名>... --output <目录> [--concurrency <个数>] [--index <index路径>]
文本转 CSV:     Roco gtx <bundle文件路径>... --output <目录> [--report <JSON路径>]
TALK PARTY 转 CSV: Roco talk <bundle文件路径>... --output <目录> [--report <JSON路径>]
歌词转 CSV:     Roco lyrics <bundle文件路径>... --output <目录> [--report <JSON路径>]
```

`--index`（默认 `index.json`）写在命令前后都可以；各命令自己的选项（如 `download-all` 的 `--converted`、
`--download`、`--limit`、`--delete-source`）要写在命令后面。每个命令的选项和说明用 `Roco <命令> --help` 查看。
参数不对时打印错误和用法，退出码非 0。资源名、bundle 路径很多时可以一行一个写在文件里，用 `@文件` 传入。

`decrypt` 把 bundle 里每个 TextAsset 解密后写到 bundle 旁边，文件名是 bundle 文件名去掉 `.unity3d`
（也就是 index 的 key，不用 TextAsset 的 `m_Name`：`cd_jp.gtx.unity3d` 的 `m_Name` 是 `CD_jp.gtx`），
一个 bundle 里有多个 TextAsset 时，之后的在名字后加 `_<path id>`。所以 `decrypt` 写出来的文件可以直接交给
`encrypt` 按名字去 index 里找 bundle。

先小批量试跑再跑全量：

```
Roco.exe download-all --converted converted --limit 20
```

# 资源转换

`download-all` 会把未转换的包放在 `--download`，把转换好的包写到 `--converted`：每个包下载完成或者因为
本地已有同名同大小的包而跳过后，都会调用 `ModelBundlePlatformConverter` 把它转成 WebGL 包。
该目录里有同名包时直接跳过转换；同名包比源包旧（源包重新下载过），或者没通过校验（读不出包头或块表，
或者带着旧版本转出的、没压小却标成 LZ4 的块，播放器读不了）时会重新转换。

加 `--delete-source` 后，转换包可用了就删掉 `--download` 里的源包（转换失败时留着，下次直接拿它重试）。
转换成功的包记在 `--converted/.converted.json`（源包文件名 → 转出它的源包 hash）：下次运行源包不在、
记录里的 hash 和 index 一致、转换包又通过校验，就直接跳过下载和转换；hash 变了，或者转换包缺失、没通过
校验，就重新下载、重新转换。记录和 `.downloaded.json` 一样每 2000 个包、以及运行结束时存一次，进程中途
被杀最多让最近一段包重新下载，不会丢掉转换好的包。

源包是不是最新，先看 index 里的 size，再看 hash：`--download` 目录里的 `.downloaded.json` 记着每个源包对应
index 里的哪个 hash。hash 没变就当作文件没变；hash 变了而 size 没变的包会重新下载，和原来的源包比较内容，
内容真的变了才换掉（两个 index 版本之间抽查 10 个这样的包，只有 1 个内容变了）。没有记录的包按 size 接受，并记成
index 当前的 hash，所以在那之前发生的、size 没变的内容变化要等它的 hash 再变一次才会被发现。

`--limit` 只处理 index 里的前 N 个资源，试跑时用，避免一上来就拉全量。

转换后的包和下载下来的包**同名**：用的是 index 里的 key（本地文件名，形如 `ch_ex086_011ami.unity3d`），
不是 `item.Name`（资源服务器上的 hash 文件名，形如 `9cc90a32….unity3d`）。下载时 `item.Name` 只用来拼 URL。

一个包下载下来的大小和 index 的 size 对不上，或者等响应头、读正文时 60 秒没收到数据，都算这次下载失败，
最多试 3 次。

拉不到最新 index 时（网络不通等）会用本地 `index.json` 继续，两边都没有才报错。

# 文本同步（ParaTranz）

`download`、`gtx`、`talk`、`lyrics` 给把游戏文本同步到 ParaTranz 的程序（ocoR）用：选哪些包、包变没变、上传哪些文件
由调用方决定，Roco 只负责下载和解析。这几个命令有任何一个资源或包失败时退出码为 1（其它命令出错时退出码仍是 0）。

- `download` 按 `--index` 下载指定的资源到 `--output`，资源名写 index 的 key（如 `cd_jp.gtx.unity3d`），文件也以它命名。
  那里已有和 index 一样大的同名文件就跳过，不转换，也不记录 hash。下载失败的处理同 `download-all`；
  不在 index 里的名字算失败。
- `gtx` 解密每个 bundle 里的 TextAsset（命名同 `decrypt`），把 `key^原文|key^原文|…` 按 `|` 拆成条目、
  在第一个 `^` 处分开、去掉首尾空白（空白的范围同 Python 的 `str.strip()`），每个 TextAsset 写成
  `--output/<TextAsset 名>.csv`（如 `cd_jp.gtx.csv`）。
- `talk` 读 `event_unit_talk_<id>.unity3d`（THEATER TALK PARTY☆ 的对话）：里面的 TextAsset 是没有加密的 JSON
  `{"commands": [...]}`，台词、标题和大字/小字都在命令的 `text` 里。每个 `text` 不为空的命令一行（去掉首尾空白，同 `gtx`），
  key 为 `<TextAsset 名>_<命令在 commands 里的三位序号>`（从 000 起；不用命令的 `label`，它在有的 talk 里有重复），
  写成 `--output/<TextAsset 名>.csv`（如 `event_unit_talk_876.csv`）。Working 活动的对话不在资源包里（要从游戏 API 拿），这里没有。
- `lyrics` 读 `scrobj_<歌>.unity3d` 里 MonoBehaviour 的 `scenario` 行，`type` 为 11 的行的 `str` 是歌词
  （去掉空串和 `ci_` 开头的贴图 id），每个包写成 `--output/<包名>_lyrics.gtx.csv`，key 为
  `lyric_<包名>_<三位序号>`（从 000 起）。没有歌词的包不写文件。

CSV 是 ParaTranz 的源文件格式：每行 `key,原文,,`（译文和备注两列留空），UTF-8 带 BOM，CRLF 换行，只有含逗号、
引号或换行的字段才加引号（同 Python csv 模块的 `QUOTE_MINIMAL`）。

`--report` 把每个包的结果写成 JSON，按 bundle 文件名记：

```json
{
  "cd_jp.gtx.unity3d": {
    "Files": [{ "Name": "cd_jp.gtx.csv", "Rows": 27486 }],
    "TextHash": "b7a0c4e8…",
    "Error": null
  }
}
```

`Error` 不是 `null` 时这个包失败了，不会写出 CSV。`TextHash` 只有 `gtx` 和 `talk` 有：包里全部 TextAsset 的内容（`gtx` 是解密后的明文，`talk` 是 JSON 原文）
依次拼起来的 SHA-256（小写十六进制），文本没变它就不变，可以拿来判断要不要重新上传。`lyrics` 的包没有歌词时 `Files` 为空、
`Error` 为 `null`。

## 代码结构

每个命令的实现单独一个文件（`Roco/Commands/`）：

| 文件 | 内容 |
| --- | --- |
| `Roco/Program.cs` | 入口：解析参数、分发命令、统一报错 |
| `Roco/CliOptions.cs` | 命令行：用 System.CommandLine 定义的命令、参数和选项 |
| `Roco/Commands/UpdateIndexCommand.cs` | `update-index`，以及被其它命令复用的 index 读取 |
| `Roco/Commands/DecryptCommand.cs` | `decrypt` |
| `Roco/Commands/EncryptCommand.cs` | `encrypt` |
| `Roco/Commands/DownloadAllCommand.cs` | `download-all`，下载 + 逐包转换 |
| `Roco/Commands/DownloadCommand.cs` | `download` |
| `Roco/Commands/GtxCommand.cs` | `gtx`，gtx 文本的拆分 |
| `Roco/Commands/TalkCommand.cs` | `talk`，TALK PARTY 对话的拆分 |
| `Roco/Commands/LyricsCommand.cs` | `lyrics`，歌词的读取 |
| `Roco/BundleDownloader.cs` | `download-all`/`download` 共用的单个 bundle 下载（大小校验、超时、重试） |
| `Roco/ParaTranzCsv.cs` | ParaTranz CSV 的写法、`gtx`/`talk` 共用的逐包转换、报告格式 |
| `Roco/ModelBundlePlatformConverter.cs` | bundle → WebGL 的转换实现 |
| `Roco/IndexModels.cs` | index.json 的数据模型与序列化上下文 |
| `Roco/BundleCrypto.cs` | TextAsset 的密钥和解密（`decrypt`/`encrypt`/`gtx` 共用） |
| `Roco/AssetUrls.cs` | 资源服务器地址 |

转换沿用 Unity 编辑器里同名 converter 的行为：把纹理数据内联进对象、把平台改成 WebGL、
丢掉因此不再被引用的 `.resS` 流并用 LZ4 压缩，写入后再逐个校验对象哈希、序列化文件布局和内嵌资源。
本来就是 WebGL + LZ4 的包不会被重写，而是逐字节保留。

转换结果先写到 `--converted` 下的临时文件，全部校验通过后才改名为正式包，所以转换失败或中断不会留下
半个包。目标包的替换优先用原子替换，平台不支持时再退回到“删除后改名”。

目标播放器使用的 Unity 编辑器版本是 6000.0.66f2；可转换的 Android 序列化版本见
`ModelBundlePlatformConverter.SupportedVersions`。

# Credits
[matsurihi.me](https://matsurihi.me): 资源版本api
