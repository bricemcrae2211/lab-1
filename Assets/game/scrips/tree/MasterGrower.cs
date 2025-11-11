using System;

public static class MasterGrower
{
    // Central global flag for all tree grower implementations to check.
    // Default enabled; call SetEnabled(false) to pause growth globally.
    public static bool Enabled { get; private set; } = true;

    // Optional event if other systems want immediate notification when master changes.
    public static event Action<bool> OnChanged;

    public static void SetEnabled(bool enabled)
    {
        if (Enabled == enabled) return;
        Enabled = enabled;
        OnChanged?.Invoke(enabled);
    }
}
