using System.Net;
using MiBus.Api.Public;

namespace MiBus.UnitTests.Public;

public sealed class PublicRateLimitingTests
{
    [Theory]
    [InlineData("200.87.10.5", "200.87.10.5")]
    [InlineData("::ffff:200.87.10.5", "200.87.10.5")]
    [InlineData("2800:cd0:1234:5678:aaaa:bbbb:cccc:dddd", "2800:cd0:1234:5678::/64")]
    [InlineData("2800:cd0:1234:5678::1", "2800:cd0:1234:5678::/64")]
    [InlineData("2800:cd0:1234:5679::1", "2800:cd0:1234:5679::/64")]
    public void PartitionKey_GroupsIpv6By64AndIpv4ByAddress(string address, string expected) =>
        Assert.Equal(expected, PublicAccess.PartitionKey(IPAddress.Parse(address)));

    [Fact]
    public void PartitionKey_WithoutAddress_IsShared() =>
        Assert.Equal("unknown", PublicAccess.PartitionKey(null));
}
