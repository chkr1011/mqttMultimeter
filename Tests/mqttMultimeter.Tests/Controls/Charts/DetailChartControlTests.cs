using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Controls.Charts;
using mqttMultimeter.Pages.BrokerDashboard;

namespace mqttMultimeter.Tests.Controls.Charts;

[TestClass]
public sealed class DetailChartControlTests
{
    [TestMethod]
    public void FormatAxisAndTooltipValues_UsesCustomValueFormatterWhenConfigured()
    {
        var control = new DetailChartControl
        {
            ValueFormatter = SysMetricParser.FormatBytes,
            Unit = "/s"
        };

        Assert.AreEqual("50 MB", control.FormatAxisValue(52_428_800));
        Assert.AreEqual("50 MB /s", control.FormatTooltipValue(52_428_800));

        control.Unit = null;
        Assert.AreEqual("50 MB", control.FormatTooltipValue(52_428_800));
    }

    [TestMethod]
    public void FormatAxisAndTooltipValues_FallsBackToCompactNumericFormatterWhenUnset()
    {
        var control = new DetailChartControl
        {
            Unit = "msg/s"
        };

        Assert.AreEqual("52.43M", control.FormatAxisValue(52_428_800));
        Assert.AreEqual("52.43M msg/s", control.FormatTooltipValue(52_428_800));
    }
}
