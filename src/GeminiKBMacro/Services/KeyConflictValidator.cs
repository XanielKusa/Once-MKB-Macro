using GeminiKBMacro.Models;

namespace GeminiKBMacro.Services;

public enum KeyAssignmentRole
{
    TargetKey,
    TriggerHotkey,
    EmergencyStopHotkey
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
            _ => (true, null)
        };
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
