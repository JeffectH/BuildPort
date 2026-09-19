using BuildPort.Core.Processes;

namespace BuildPort.Core.Secrets;

/// <summary>Builds the store chain BuildPort uses when nothing else is configured.</summary>
public static class SecretStoreFactory
{
    /// <summary>
    /// Environment first (so CI always has a way to override), then whichever native keystore
    /// fits the current OS. A store that reports itself unavailable is left out entirely rather
    /// than kept around to fail on every call.
    /// </summary>
    public static IReadOnlyList<ISecretStore> CreateDefault(IProcessRunner processRunner)
    {
        List<ISecretStore> stores = [new EnvironmentSecretStore()];

        ISecretStore nativeStore = OperatingSystem.IsWindows()
            ? new DpapiSecretStore()
            : OperatingSystem.IsMacOS()
                ? new KeychainSecretStore(processRunner)
                : new SecretToolSecretStore(processRunner);

        if (nativeStore.IsAvailable)
        {
            stores.Add(nativeStore);
        }

        return stores;
    }
}
