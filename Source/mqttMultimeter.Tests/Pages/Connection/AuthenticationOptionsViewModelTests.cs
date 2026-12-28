using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Connection;

namespace mqttMultimeter.Tests.Pages.Connection;

[TestClass]
public sealed class AuthenticationOptionsViewModelTests
{
    [TestMethod]
    public void Constructor_InitializesEmptyCredentialsAndDisabledSaveFlags()
    {
        var options = new AuthenticationOptionsViewModel();

        Assert.AreEqual(string.Empty, options.UserName);
        Assert.AreEqual(string.Empty, options.Password);
        Assert.IsFalse(options.SavePassword);
        Assert.AreEqual(string.Empty, options.AuthenticationMethod);
        Assert.AreEqual(string.Empty, options.AuthenticationData);
        Assert.IsFalse(options.SaveAuthenticationData);
        Assert.AreEqual(string.Empty, options.CertificatePath);
        Assert.AreEqual(string.Empty, options.CertificatePassword);
        Assert.IsFalse(options.SaveCertificatePassword);
    }
}
