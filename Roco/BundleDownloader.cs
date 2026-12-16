namespace Roco;

/// <summary>
/// 从资源服务器下载一个 bundle 到指定路径：下下来的大小和 index 里的 size 对不上、或者等不到数据都算这次失败，
/// 删掉没下完的文件后重试，最多 <see cref="MaxRetries"/> 次。download-all 和 download 共用。
/// </summary>
internal sealed class BundleDownloader(Action<string> log) : IDisposable
{
    const int MaxRetries = 3;
    const int RetryDelayMs = 2000;

    /// <summary>
    /// 等响应头、等正文的每一次读取都最多这么久，超时算这次下载失败、重试。
    /// HttpClient.Timeout 只管到响应头为止，正文读到一半连接卡住时没有它就会一直等下去。
    /// </summary>
    static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(60);

    readonly HttpClient httpClient = new() { Timeout = ReadTimeout };

    /// <summary>
    /// remoteName 是资源服务器上的 hash 文件名，displayName 是本地文件名（log 里用），label 是 log 的前缀。
    /// 成功返回 true；失败时每次尝试的原因都已经打印过，文件不会留下。
    /// </summary>
    public async Task<bool> DownloadAsync(string label, string displayName, string remoteName, uint size, int version, string filePath)
    {
        var assetUrl = AssetUrls.ForBundle(version, remoteName);

        for (var attempt = 1; attempt <= MaxRetries; attempt++)
        {
            try
            {
                using var response = await httpClient.GetStreamAsync(assetUrl).ConfigureAwait(false);
                using var fileStream = File.Create(filePath);
                await CopyWithReadTimeoutAsync(response, fileStream).ConfigureAwait(false);
                if (fileStream.Length != size)
                    throw new InvalidDataException($"下载的大小 {fileStream.Length} 和 index 的 {size} 不一致");

                if (attempt > 1)
                {
                    log($"{label} {displayName} 第 {attempt} 次尝试 download 成功");
                }
                return true;
            }
            catch (Exception ex)
            {
                try
                {
                    if (File.Exists(filePath))
                    {
                        File.Delete(filePath);
                    }
                }
                catch { }

                if (attempt < MaxRetries)
                {
                    log(
                        $"{label} {displayName} download 失败（第 {attempt}/{MaxRetries} 次）：" +
                        $"{ex.Message}，{RetryDelayMs / 1000} 秒后重试..."
                    );
                    await Task.Delay(RetryDelayMs).ConfigureAwait(false);
                }
                else
                {
                    log(
                        $"{label} {displayName} download 失败（已达最大重试次数 {MaxRetries}）：" +
                        $"{ex.Message}"
                    );
                }
            }
        }

        return false;
    }

    public void Dispose() => httpClient.Dispose();

    /// <summary>把响应正文写进文件；一次读取 <see cref="ReadTimeout"/> 内没收到数据就当这次下载失败。</summary>
    static async Task CopyWithReadTimeoutAsync(Stream source, Stream destination)
    {
        var buffer = new byte[81920];
        while (true)
        {
            int read;
            using (var idle = new CancellationTokenSource(ReadTimeout))
            {
                try
                {
                    read = await source.ReadAsync(buffer, idle.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (idle.IsCancellationRequested)
                {
                    throw new TimeoutException($"{ReadTimeout.TotalSeconds:F0} 秒没有收到数据");
                }
            }

            if (read == 0)
                return;
            await destination.WriteAsync(buffer.AsMemory(0, read)).ConfigureAwait(false);
        }
    }
}
