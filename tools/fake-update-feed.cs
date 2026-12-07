// File-based apps are set up for native AOT by default; this tool uses reflection-based JSON, so turn that off.
#:property PublishAot=false

// A pretend GitHub Releases feed on this PC, for trying ByteBough's updater without publishing anything.
//
//   dotnet run tools/fake-update-feed.cs -- <path to ByteBough-Setup.exe> <version> [--port 8765] [--bad-hash]
//
// Then start ByteBough with BYTEBOUGH_UPDATE_FEED=http://localhost:8765/releases.json.
// --bad-hash serves a wrong SHA-256, to check that a damaged download is refused.
// ByteBough only accepts a feed on localhost / 127.0.0.1, and only files from that same address.

using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

if (args.Length < 2 || !File.Exists(args[0]))
{
    Console.Error.WriteLine("Usage: dotnet run tools/fake-update-feed.cs -- <ByteBough-Setup.exe> <version> [--port 8765] [--bad-hash]");
    return 1;
}

var installerPath = Path.GetFullPath(args[0]);
var version = args[1].TrimStart('v');
var portIndex = Array.IndexOf(args, "--port");
var port = portIndex >= 0 && portIndex + 1 < args.Length ? int.Parse(args[portIndex + 1]) : 8765;
var badHash = args.Contains("--bad-hash");

var origin = $"http://localhost:{port}/";
var hash = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(installerPath)));
if (badHash)
{
    hash = new string('0', 64);
}

var releases = JsonSerializer.Serialize(new[]
{
    new
    {
        tag_name = "v" + version,
        draft = false,
        prerelease = false,
        html_url = "https://github.com/draymcfarlane/ByteBough/releases",
        body = $"## What's Changed\n* A test update to {version}, served from this PC.\n\n**Full Changelog**: nothing real",
        assets = new object[]
        {
            new { name = "ByteBough-Setup.exe", browser_download_url = origin + "files/ByteBough-Setup.exe", size = new FileInfo(installerPath).Length },
            new { name = "ByteBough-Setup.exe.sha256", browser_download_url = origin + "files/ByteBough-Setup.exe.sha256", size = 85 },
        },
    },
});

using var listener = new HttpListener();
listener.Prefixes.Add(origin);
listener.Start();
Console.WriteLine($"Serving v{version} at {origin}releases.json{(badHash ? " (with a wrong SHA-256)" : "")}. Ctrl+C stops it.");

while (true)
{
    var context = await listener.GetContextAsync();
    var path = context.Request.Url?.AbsolutePath ?? "";
    Console.WriteLine($"{DateTime.Now:HH:mm:ss} {context.Request.HttpMethod} {path} ({context.Request.UserAgent})");

    var response = context.Response;
    try
    {
        switch (path)
        {
            case "/releases.json":
                await Write(response, Encoding.UTF8.GetBytes(releases), "application/json");
                break;
            case "/files/ByteBough-Setup.exe.sha256":
                await Write(response, Encoding.ASCII.GetBytes(hash + "  ByteBough-Setup.exe\n"), "text/plain");
                break;
            case "/files/ByteBough-Setup.exe":
                response.ContentType = "application/octet-stream";
                response.ContentLength64 = new FileInfo(installerPath).Length;
                await using (var file = File.OpenRead(installerPath))
                {
                    await file.CopyToAsync(response.OutputStream);
                }

                break;
            default:
                response.StatusCode = 404;
                break;
        }
    }
    catch (HttpListenerException)
    {
        // The app cancelled the download.
    }
    finally
    {
        response.Close();
    }
}

static async Task Write(HttpListenerResponse response, byte[] body, string type)
{
    response.ContentType = type;
    response.ContentLength64 = body.Length;
    await response.OutputStream.WriteAsync(body);
}
