using GoRoom.Engine;

namespace GoRoom.Engine.Tests;

public class ArchitectureTests
{
    [Fact]
    public void 引擎不依賴網頁框架與資料庫()
    {
        var references = typeof(GoGame).Assembly.GetReferencedAssemblies().Select(name => name.Name!);

        Assert.All(references, name => Assert.False(
            name.StartsWith("Microsoft.AspNetCore") || name.StartsWith("Microsoft.EntityFrameworkCore"),
            $"引擎不應參考 {name}"));
    }
}
