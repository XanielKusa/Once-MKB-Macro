using GeminiKBMacro.Models;
using GeminiKBMacro.Services;

namespace GeminiKBMacro.Tests;

public class KeyConflictValidatorTests
{
    private static readonly KeyBinding KeyF = new(0x46, 0x21, false, "F");
    private static readonly KeyBinding KeyF6 = new(0x75, 0x40, false, "F6");
    private static readonly KeyBinding KeyF8 = new(0x77, 0x42, false, "F8");
    private static readonly KeyBinding MainEnter = new(0x0D, 0x1C, false, "Enter");
    private static readonly KeyBinding NumpadEnter = new(0x0D, 0x1C, true, "Numpad Enter");

    public void ValidateCandidate_AllowsDistinctKeys()
    {
        var (isValid, error) = KeyConflictValidator.ValidateCandidate(
            KeyAssignmentRole.TriggerHotkey,
            KeyF6,
            KeyF,
            KeyF6,
            KeyF8);

        TestAssert.True(isValid);
        TestAssert.Null(error);
    }

    public void ValidateCandidate_RejectsTriggerMatchingTargetKey()
    {
        var (isValid, error) = KeyConflictValidator.ValidateCandidate(
            KeyAssignmentRole.TriggerHotkey,
            KeyF,
            KeyF,
            KeyF6,
            KeyF8);

        TestAssert.False(isValid);
        TestAssert.NotNull(error);
    }

    public void ValidateCandidate_RejectsTargetMatchingTriggerHotkey()
    {
        var (isValid, error) = KeyConflictValidator.ValidateCandidate(
            KeyAssignmentRole.TargetKey,
            KeyF6,
            KeyF,
            KeyF6,
            KeyF8);

        TestAssert.False(isValid);
        TestAssert.NotNull(error);
    }

    public void ValidateCandidate_RejectsEmergencyStopMatchingTriggerOrTarget()
    {
        var (validVsTarget, _) = KeyConflictValidator.ValidateCandidate(
            KeyAssignmentRole.EmergencyStopHotkey,
            KeyF,
            KeyF,
            KeyF6,
            KeyF8);

        var (validVsTrigger, _) = KeyConflictValidator.ValidateCandidate(
            KeyAssignmentRole.EmergencyStopHotkey,
            KeyF6,
            KeyF,
            KeyF6,
            KeyF8);

        TestAssert.False(validVsTarget);
        TestAssert.False(validVsTrigger);
    }

    public void ValidateCandidate_DistinguishesExtendedKeysWithSameScanCode()
    {
        // Main Enter (0x1C, non-extended) and Numpad Enter (0x1C, extended) are distinct physical keys.
        var (isValid, error) = KeyConflictValidator.ValidateCandidate(
            KeyAssignmentRole.TriggerHotkey,
            NumpadEnter,
            MainEnter,
            KeyF6,
            KeyF8);

        TestAssert.True(isValid);
        TestAssert.Null(error);
    }
}
