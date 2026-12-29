using Jellyfin.Plugin.LastCall.Maintainerr;
using Jellyfin.Plugin.LastCall.Votes;
using Jellyfin.Plugin.LastCall.Web;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.LastCall;

/// <summary>
/// Tells Jellyfin which parts to create, once each.
/// </summary>
public class ServiceRegistrator : IPluginServiceRegistrator
{
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<MaintainerrClient>();
        serviceCollection.AddSingleton<VoteStore>();
        serviceCollection.AddSingleton<LastCallService>();
        serviceCollection.AddSingleton<PageLoader>();
        serviceCollection.AddHostedService(services => services.GetRequiredService<PageLoader>());
    }
}
