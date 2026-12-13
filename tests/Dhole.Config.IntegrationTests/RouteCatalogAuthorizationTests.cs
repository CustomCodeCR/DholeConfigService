using System.Security.Claims;
using Dhole.Config.Api.Authorization;
using Microsoft.AspNetCore.Http;

namespace Dhole.Config.IntegrationTests;

[TestClass]
public sealed class RouteCatalogAuthorizationTests
{
    [TestMethod]
    [DataRow(true, true, true, "config", "dhole-route-discovery", "", true)]
    [DataRow(false, true, true, "config", "dhole-route-discovery", "", false)]
    [DataRow(true, false, true, "config", "dhole-route-discovery", "", false)]
    [DataRow(true, true, false, "config", "dhole-route-discovery", "", false)]
    [DataRow(true, true, true, "auth", "dhole-route-discovery", "", false)]
    [DataRow(true, true, true, "config", "other-service", "", false)]
    [DataRow(true, true, true, "config", "", "", false)]
    [DataRow(true, true, true, "config", "dhole-route-discovery", "session_id", false)]
    [DataRow(true, true, true, "config", "dhole-route-discovery", "sid", false)]
    [DataRow(true, true, true, "config", "dhole-route-discovery", "impersonation", false)]
    public void RequiresDedicatedMachineCapability(bool authenticated, bool machine, bool exactScope,
        string target, string source, string extraClaim, bool expected)
    {
        var claims = new List<Claim>
        {
            new("sub", machine ? "31b0f3f4-9187-4667-b85c-b871ce6399ab" : Guid.NewGuid().ToString()),
            new("scope", exactScope ? RouteCatalogAuthorization.Scope : "integrations.thirdparty.manage * dhole.config.internal.*"),
            new("integration_target", target),
            new("integration_source", source)
        };
        if (extraClaim.Length > 0) claims.Add(new(extraClaim, "true"));
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticated ? "jwt" : null)) };
        Assert.AreEqual(expected, RouteCatalogAuthorization.Allows(http));
    }
}
