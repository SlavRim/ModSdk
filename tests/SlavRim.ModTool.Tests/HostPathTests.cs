using SlavRim.ModTool.Infrastructure;

namespace SlavRim.ModTool.Tests;

public class HostPathTests
{
    [Fact]
    public void Convert_MapsWindowsDrivePathsOntoTheMountRoot()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        Assert.Equal("/mnt/e/dev/RimWorld", HostPath.Convert(@"E:\dev\RimWorld", "/mnt/"));
        Assert.Equal("/mnt/c/Program Files (x86)/Steam/", HostPath.Convert("C:/Program Files (x86)/Steam/", "/mnt"));
    }

    [Fact]
    public void Convert_LeavesOtherPathsAlone()
    {
        Assert.Equal("/home/me/RimWorld", HostPath.Convert("/home/me/RimWorld"));
        Assert.Equal("relative/dir", HostPath.Convert("relative/dir"));
    }
}
