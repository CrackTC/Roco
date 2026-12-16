using System.Collections.Concurrent;

namespace Roco.Commands;

/// <summary>
/// 下载指定的资源：按 index 的 key 找到资源服务器上的文件，下载到 --output，文件名就是 key。
/// 那里已有和 index 一样大的同名文件就跳过。不转换，也不记录 hash：选哪些包、包变没变由调用方决定（ocoR 用自己的 manifest）。
/// </summary>
internal static class DownloadCommand
{
    /// <summary>有资源不在 index 里、或者下载失败时返回 1。</summary>
    public static int Run(string indexPath, IReadOnlyList<string> names, string outputPath, int concurrency)
    {
        var index = UpdateIndexCommand.Load(indexPath);
        var output = Path.GetFullPath(outputPath);
        Directory.CreateDirectory(output);

        var consoleLock = new object();
        void Log(string message)
        {
            lock (consoleLock)
            {
                Console.WriteLine(message);
            }
        }

        var unique = names.Distinct(StringComparer.Ordinal).ToList();
        var failed = new ConcurrentBag<string>();
        var downloaded = 0;
        var skipped = 0;
        using var downloader = new BundleDownloader(Log);
        using var semaphore = new SemaphoreSlim(concurrency);

        async Task DownloadOneAsync(int position, string name)
        {
            var label = $"[{position + 1}/{unique.Count}]";
            // 只收不带目录的文件名，免得写到 --output 外面
            if (name.Length == 0 || Path.GetFileName(name) != name || name is "." or "..")
            {
                Log($"{label} {name} 不是一个文件名");
                failed.Add(name);
                return;
            }

            if (!index.Items.TryGetValue(name, out var item))
            {
                Log($"{label} {name} 不在 index（version {index.Version}）里");
                failed.Add(name);
                return;
            }

            var filePath = Path.Combine(output, name);
            if (File.Exists(filePath) && new FileInfo(filePath).Length == item.Size)
            {
                Interlocked.Increment(ref skipped);
                return;
            }

            await semaphore.WaitAsync().ConfigureAwait(false);
            try
            {
                if (await downloader.DownloadAsync(label, name, item.Name, item.Size, index.Version, filePath).ConfigureAwait(false))
                {
                    Interlocked.Increment(ref downloaded);
                    Log($"{label} {name} 下载完成");
                }
                else
                {
                    failed.Add(name);
                }
            }
            finally
            {
                semaphore.Release();
            }
        }

        Task.WaitAll(unique.Select((name, position) => Task.Run(() => DownloadOneAsync(position, name))).ToArray());

        Console.WriteLine($"共 {unique.Count}：下载 {downloaded}，已有同大小的文件跳过 {skipped}，失败 {failed.Count}");
        if (!failed.IsEmpty)
        {
            Console.WriteLine("失败：" + string.Join(", ", failed.Order(StringComparer.Ordinal)));
            return 1;
        }

        return 0;
    }
}
