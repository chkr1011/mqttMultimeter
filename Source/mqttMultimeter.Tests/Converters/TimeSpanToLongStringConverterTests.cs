using System;
using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Converters;

namespace mqttMultimeter.Tests.Converters;

[TestClass]
public sealed class TimeSpanToLongStringConverterTests
{
    [TestMethod]
    public void Convert_FormatsTimeSpanWithMilliseconds()
    {
        var value = new TimeSpan(0, 1, 23, 45, 678);

        var result = TimeSpanToLongStringConverter.Instance.Convert(value, typeof(string), null, CultureInfo.InvariantCulture);

        Assert.AreEqual("01:23:45:6780", result);
    }

    [TestMethod]
    public void Convert_ReturnsDash_WhenValueIsNotTimeSpan()
    {
        Assert.AreEqual("-", TimeSpanToLongStringConverter.Instance.Convert(null, typeof(string), null, CultureInfo.InvariantCulture));
        Assert.AreEqual("-", TimeSpanToLongStringConverter.Instance.Convert("invalid", typeof(string), null, CultureInfo.InvariantCulture));
    }

    [TestMethod]
    public void ConvertBack_ReturnsNull()
    {
        var result = TimeSpanToLongStringConverter.Instance.ConvertBack("01:02:03:0000", typeof(TimeSpan), null, CultureInfo.InvariantCulture);

        Assert.IsNull(result);
    }
}
