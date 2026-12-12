using Synentra.Application.Common.Plugins;

namespace Synentra.Infrastructure.Plugins;

public sealed class PluginResolver(PluginCatalog catalog) : IPluginResolver
{
    public bool HasRegistration(string? pluginId) => pluginId is not null && catalog.All.Any(x => x.Id == pluginId);

    public IPluginRegistrationInfo? Find(string pluginId, string version)
    {
        var p = catalog.All.SingleOrDefault(x => x.Id == pluginId && x.Version == version);
        return p is null ? null : new(p.Id, p.Version, p.ConfigurationJsonSchema);
    }
}
