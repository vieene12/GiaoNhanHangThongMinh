#nullable enable
using System;
using System.IO;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using SDMS.Data;
using SDMS.Services;

namespace SDMS.Tests;

internal static class OperationalTestFactory
{
    public static DeliveryOperationsService Operations(ApplicationDbContext db, TimeProvider? clock = null, int attempts = 3) =>
        new(db, Options.Create(new DeliveryOperationsOptions { MaxCustomerAttempts = attempts }), clock);
    public static IFormFile Proof() => new FormFile(new MemoryStream(Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jU1sAAAAASUVORK5CYII=")),
        0, 68, "proofImageFile", "test.png") { Headers = new HeaderDictionary(), ContentType = "image/png" };
    public static IWebHostEnvironment Environment() => new TestEnvironment();
    private sealed class TestEnvironment : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "SDMS";
        public string EnvironmentName { get; set; } = "Development";
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public string WebRootPath { get; set; } = Path.Combine(Path.GetTempPath(), "sdms-proof-tests-" + Guid.NewGuid().ToString("N"));
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    }
}
