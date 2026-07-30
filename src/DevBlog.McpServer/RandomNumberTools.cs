using System.ComponentModel;
using ModelContextProtocol.Server;

namespace DevBlog.McpServer;

[McpServerToolType]
public static class RandomNumberTools
{
    [McpServerTool, Description("Generates a random number between the specified minimum and maximum values.")]
    public static int GetRandomNumber(int min = 0, int max = 100) => Random.Shared.Next(min, max);
}
