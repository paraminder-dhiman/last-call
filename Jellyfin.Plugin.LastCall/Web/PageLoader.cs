using System;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.LastCall.Web;

/// <summary>
/// Gets the plugin's two files onto Jellyfin's page, through the File Transformation plugin. No file of Jellyfin is changed.
/// The two plugins can't know each other's code, so this looks File Transformation up by name while Jellyfin runs.
/// </summary>
public sealed class PageLoader(ILogger<PageLoader> logger) : BackgroundService
{
    private static readonly Guid _id = Guid.Parse("b1f7c9a4-6f0e-4d0b-9f5b-3f1f6a1f2c11");         // the name of this change at File Transformation
    private static readonly TimeSpan[] _tries = [TimeSpan.Zero, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(60)];

    /// <summary>Gets a value indicating whether the page loads the plugin's files.</summary>
    public bool Ready { get; private set; }

    /// <summary>Gets why not, in words for an admin.</summary>
    public string? Problem { get; private set; } = "Jellyfin is still starting. Look again in a minute.";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        foreach (var wait in _tries)
        {
            await Task.Delay(wait, stoppingToken).ConfigureAwait(false);     // File Transformation may load after this plugin
            Problem = Register();
            if (Problem is null)
            {
                Ready = true;
                logger.LogInformation("Last Call is on Jellyfin's page.");
                return;
            }
        }

        logger.LogError("Last Call can't show anything. {Problem}", Problem);
    }

    private static string? Register()
    {
        try
        {
            var other = AssemblyLoadContext.All.SelectMany(c => c.Assemblies).FirstOrDefault(a => a.GetName().Name == "Jellyfin.Plugin.FileTransformation");
            if (other is null)
            {
                return "The File Transformation plugin is missing or switched off. Install it, then restart Jellyfin.";
            }

            var method = other.GetType("Jellyfin.Plugin.FileTransformation.PluginInterface")?.GetMethod("RegisterTransformation", BindingFlags.Public | BindingFlags.Static);
            var kind = method?.GetParameters() is [var only] ? only.ParameterType : null;
            var parse = kind?.GetMethod("Parse", BindingFlags.Public | BindingFlags.Static, [typeof(string)]);
            if (method is null || parse is null)
            {
                return "This version of the File Transformation plugin works differently. Last Call needs an update for it.";
            }

            // Its own kind of JSON object, made by its own copy of the library, or it would not accept it.
            var wish = parse.Invoke(null, [JsonSerializer.Serialize(new
            {
                id = _id,
                fileNamePattern = "index.html",
                callbackAssembly = typeof(PagePatch).Assembly.FullName,
                callbackClass = typeof(PagePatch).FullName,
                callbackMethod = nameof(PagePatch.Apply)
            })]);
            method.Invoke(null, [wish]);
            return null;
        }
        catch (Exception e) when (e is TargetInvocationException or InvalidOperationException or ArgumentException or MemberAccessException or AmbiguousMatchException)
        {
            return "The File Transformation plugin did not accept Last Call. " + (e.InnerException ?? e).Message;
        }
    }
}
