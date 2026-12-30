using OnceMKBMacro.Models;

namespace OnceMKBMacro.Services;

public enum KeyAssignmentRole
{
    TargetKey,
    TriggerHotkey,
    EmergencyStopHotkey,
    PresetTriggerHotkey,
    RecordToggleHotkey,
    RecordPauseHotkey
}

/// <summary>
/// Validates that the spammed target key, start/stop trigger, and emergency stop hotkey
/// are all distinct physical keys.
/// </summary>
public static class KeyConflictValidator
{
    public static (bool IsValid, string? ErrorMessage) ValidateCandidate(
        KeyAssignmentRole role,
        KeyBinding candidate,
        KeyBinding currentTarget,
        KeyBinding currentTrigger,
        KeyBinding currentEmergencyStop)
    {
        ArgumentNullException.ThrowIfNull(candidate);

        return role switch
        {
            KeyAssignmentRole.TargetKey => ValidateTarget(candidate, currentTrigger, currentEmergencyStop),
            KeyAssignmentRole.TriggerHotkey => ValidateTrigger(candidate, currentTarget, currentEmergencyStop),
            KeyAssignmentRole.EmergencyStopHotkey => ValidateEmergencyStop(candidate, currentTarget, currentTrigger),
            KeyAssignmentRole.PresetTriggerHotkey => ValidatePresetTrigger(candidate, currentTarget, currentEmergencyStop),
            _ => (true, null)
        };
    }

    public static (bool IsValid, string? ErrorMessage) ValidatePresetTrigger(
        KeyBinding candidate,
        KeyBinding? targetKey,
        KeyBinding emergencyStop)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(emergencyStop);

        if (candidate.MatchesPhysicalKey(emergencyStop))
        {
            return (false, $"Preset Start/Stop trigger cannot be the same as the Global Emergency Stop hotkey ({emergencyStop.DisplayName}).");
        }

        if (targetKey is not null && candidate.MatchesPhysicalKey(targetKey))
        {
            return (false, $"Preset Start/Stop trigger cannot be the same as the spammed key ({targetKey.DisplayName}).");
        }

        return (true, null);
    }

    public static (bool IsValid, string? ErrorMessage) ValidateRecordingHotkey(
        KeyAssignmentRole role,
        KeyBinding candidate,
        KeyBinding targetKey,
        KeyBinding triggerHotkey,
        KeyBinding emergencyStop,
        KeyBinding? otherRecordingHotkey)
    {
        ArgumentNullException.ThrowIfNull(candidate);

        var label = role == KeyAssignmentRole.RecordPauseHotkey
            ? "Pause / Resume Recording hotkey"
            : "Start / Stop Recording hotkey";

        if (candidate.MatchesPhysicalKey(emergencyStop))
        {
            return (false, $"{label} cannot be the same as the Global Emergency Stop hotkey ({emergencyStop.DisplayName}).");
        }

        if (candidate.MatchesPhysicalKey(triggerHotkey))
        {
            return (false, $"{label} cannot be the same as the Start/Stop Trigger hotkey ({triggerHotkey.DisplayName}).");
        }

        if (role == KeyAssignmentRole.RecordToggleHotkey && candidate.MatchesPhysicalKey(targetKey))
        {
            return (false, $"{label} cannot be the same as the target key ({targetKey.DisplayName}).");
        }

        if (otherRecordingHotkey is not null && candidate.MatchesPhysicalKey(otherRecordingHotkey))
        {
            return (false, $"{label} cannot be the same as the other recording hotkey ({otherRecordingHotkey.DisplayName}).");
        }

        return (true, null);
    }

    private static (bool IsValid, string? ErrorMessage) ValidateTarget(
        KeyBinding candidate,
        KeyBinding trigger,
        KeyBinding emergencyStop)
    {
        if (candidate.MatchesPhysicalKey(trigger))
        {
            return (false, $"Target key cannot be the same as the Start/Stop trigger ({trigger.DisplayName}).");
        }

        if (candidate.MatchesPhysicalKey(emergencyStop))
        {
            return (false, $"Target key cannot be the same as the Emergency Stop hotkey ({emergencyStop.DisplayName}).");
        }

        return (true, null);
    }

    private static (bool IsValid, string? ErrorMessage) ValidateTrigger(
        KeyBinding candidate,
        KeyBinding target,
        KeyBinding emergencyStop)
    {
        if (candidate.MatchesPhysicalKey(target))
        {
            return (false, $"Start/Stop trigger cannot be the same as the spammed key ({target.DisplayName}).");
        }

        if (candidate.MatchesPhysicalKey(emergencyStop))
        {
            return (false, $"Start/Stop trigger cannot be the same as the Emergency Stop hotkey ({emergencyStop.DisplayName}).");
        }

        return (true, null);
    }

    private static (bool IsValid, string? ErrorMessage) ValidateEmergencyStop(
        KeyBinding candidate,
        KeyBinding target,
        KeyBinding trigger)
    {
        if (candidate.MatchesPhysicalKey(target))
        {
            return (false, $"Emergency Stop hotkey cannot be the same as the spammed key ({target.DisplayName}).");
        }

        if (candidate.MatchesPhysicalKey(trigger))
        {
            return (false, $"Emergency Stop hotkey cannot be the same as the Start/Stop trigger ({trigger.DisplayName}).");
        }

        return (true, null);
    }
}
