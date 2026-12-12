using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace FixFlow.IntegrationTests;

public class FixFlowWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly string _ephemeralJwtSecret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Jwt:SecretKey", _ephemeralJwtSecret);
    }
}
