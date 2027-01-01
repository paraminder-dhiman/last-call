using Jellyfin.Plugin.LastCall.Arr;
using Jellyfin.Plugin.LastCall.Discord;
using Jellyfin.Plugin.LastCall.History;
using Jellyfin.Plugin.LastCall.Maintainerr;
using Jellyfin.Plugin.LastCall.Reports;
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
        serviceCollection.AddSingleton<HistoryStore>();
        serviceCollection.AddSingleton<SizeBook>();
        serviceCollection.AddSingleton<Unfinished>();
        serviceCollection.AddSingleton(_ => new DiscordClient());
        serviceCollection.AddSingleton<KeyStore>();
        serviceCollection.AddSingleton<ArrClient>();
        serviceCollection.AddSingleton<ReportStore>();
        serviceCollection.AddSingleton<Lookout>();
        serviceCollection.AddHostedService(services => services.GetRequiredService<Lookout>());
        serviceCollection.AddSingleton<ReportService>();
        serviceCollection.AddHostedService(services => services.GetRequiredService<ReportService>());
        serviceCollection.AddSingleton<LastCallService>();
        serviceCollection.AddSingleton<PageLoader>();
        serviceCollection.AddHostedService(services => services.GetRequiredService<PageLoader>());
    }
}
