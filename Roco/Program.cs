using System.CommandLine;

namespace Roco;

internal static class Program
{
    static int Main(string[] args)
    {
        var parseResult = CliOptions.Build().Parse(args);
        try
        {
            // 参数不对时 System.CommandLine 打印错误和用法，返回非 0
            return parseResult.Invoke(new InvocationConfiguration { EnableDefaultExceptionHandler = false });
        }
        catch (Exception ex)
        {
            // 网络和文件系统的失败都以一条错误信息结束，而不是一堆堆栈；退出码和以前一样是 0
            Console.WriteLine($"执行失败：{ex.Message}");
            return 0;
        }
    }
}
