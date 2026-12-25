using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Converters;

namespace mqttMultimeter.Tests.Converters;

[TestClass]
public sealed class ObjectConverterTests
{
    [TestMethod]
    public void IsNull_ReturnsTrueOnlyForNull()
    {
        Assert.IsTrue((bool)ObjectConverter.IsNull.Convert(null, typeof(bool), null, CultureInfo.InvariantCulture)!);
        Assert.IsFalse((bool)ObjectConverter.IsNull.Convert("value", typeof(bool), null, CultureInfo.InvariantCulture)!);
    }

    [TestMethod]
    public void IsNotNull_ReturnsTrueOnlyForNonNull()
    {
        Assert.IsFalse((bool)ObjectConverter.IsNotNull.Convert(null, typeof(bool), null, CultureInfo.InvariantCulture)!);
        Assert.IsTrue((bool)ObjectConverter.IsNotNull.Convert(42, typeof(bool), null, CultureInfo.InvariantCulture)!);
    }
}
