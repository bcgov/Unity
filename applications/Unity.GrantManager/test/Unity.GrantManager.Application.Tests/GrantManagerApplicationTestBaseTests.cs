using Quartz.Simpl;
using Quartz.Xml;
using Shouldly;
using Xunit;

namespace Unity.GrantManager;

public class GrantManagerApplicationTestBaseTests
{
    [Fact]
    public void QuartzLogging_Should_RemainUsable_AfterAnotherTestHostIsDisposed()
    {
        using var activeHost = new TestHost();
        using (var otherHost = new TestHost())
        {
        }

        Should.NotThrow(() => new XMLSchedulingDataProcessor(new SimpleTypeLoadHelper()));
    }

    private sealed class TestHost : GrantManagerTestBase<GrantManagerApplicationTestModule>
    {
    }
}
