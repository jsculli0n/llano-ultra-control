using Llano.Core;

namespace Llano.App;

// A single USB worker owns this cache. Recheck all interfaces before writing.
internal sealed class CoolerDiscovery
{
    private static readonly TimeSpan DiscoveryInterval = TimeSpan.FromSeconds(4);
    private IReadOnlyList<HidCooler> devices = [];
    private TimeSpan nextDiscovery;
    private bool previouslyResponded;

    public (IReadOnlyList<HidCooler> Devices, V12UltraStatus? Status, string? Failure) Poll(TimeSpan now, bool force = false)
    {
        bool discovered = force || now >= nextDiscovery;
        if (discovered) Discover(now);
        string? failure = null;
        var status = devices.Count == 1 ? devices[0].ReadStatus(out failure) : null;
        if (!discovered && previouslyResponded && status is null)
        {
            Discover(now);
            status = devices.Count == 1 ? devices[0].ReadStatus(out failure) : null;
        }
        previouslyResponded = status is not null;
        return (devices, status, devices.Count == 1 ? failure : null);
    }

    private void Discover(TimeSpan now)
    {
        devices = HidCooler.Find();
        nextDiscovery = now + DiscoveryInterval;
    }
}
