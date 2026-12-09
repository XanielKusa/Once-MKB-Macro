using OnceMKBMacro.Tests;

var tests = new (string Name, Func<Task> Run)[]
{
    ("IntervalCalculator.CombinesAndEnforcesMinimum", () => { new IntervalCalculatorTests().CalculateEffectiveIntervalMs_CombinesAndEnforcesMinimum(); return Task.CompletedTask; }),
    ("IntervalCalculator.OffsetDisabledReturnsExactBase", () => { new IntervalCalculatorTests().CalculateNextIntervalMs_WhenOffsetDisabled_ReturnsExactBaseInterval(); return Task.CompletedTask; }),
    ("IntervalCalculator.OffsetNeverBelowMinimum", () => { new IntervalCalculatorTests().CalculateNextIntervalMs_WhenOffsetEnabled_NeverFallsBelowMinimum(); return Task.CompletedTask; }),
    ("IntervalCalculator.OffsetSymmetricRange", () => { new IntervalCalculatorTests().CalculateNextIntervalMs_StaysWithinSymmetricRangeAboveMinimum(); return Task.CompletedTask; }),
    ("IntervalCalculator.EffectiveRangeClampsLowerBound", () => { new IntervalCalculatorTests().CalculateEffectiveRange_ClampsLowerBoundToMinimum(); return Task.CompletedTask; }),

    ("KeyConflictValidator.AllowsDistinctKeys", () => { new KeyConflictValidatorTests().ValidateCandidate_AllowsDistinctKeys(); return Task.CompletedTask; }),
    ("KeyConflictValidator.RejectsTriggerMatchingTarget", () => { new KeyConflictValidatorTests().ValidateCandidate_RejectsTriggerMatchingTargetKey(); return Task.CompletedTask; }),
    ("KeyConflictValidator.RejectsTargetMatchingTrigger", () => { new KeyConflictValidatorTests().ValidateCandidate_RejectsTargetMatchingTriggerHotkey(); return Task.CompletedTask; }),
    ("KeyConflictValidator.RejectsEmergencyStopConflicts", () => { new KeyConflictValidatorTests().ValidateCandidate_RejectsEmergencyStopMatchingTriggerOrTarget(); return Task.CompletedTask; }),
    ("KeyConflictValidator.DistinguishesExtendedKeys", () => { new KeyConflictValidatorTests().ValidateCandidate_DistinguishesExtendedKeysWithSameScanCode(); return Task.CompletedTask; }),

    ("NativeStructLayout.InputStructSizeMatchesWin32Abi", () => { new NativeStructLayoutTests().InputStructSize_MatchesWin32AbiSize(); return Task.CompletedTask; }),

    ("SpamEngineService.StartAndStopSendsPairedEvents", () => new SpamEngineServiceTests().StartAndStop_SendsPairedKeyEventsAndReleasesHeldKeys()),
    ("SpamEngineService.FocusGatingPausesAndResumes", () => new SpamEngineServiceTests().FocusGating_PausesSendingWhenTargetWindowNotFocusedAndResumesWhenFocused()),

    ("SettingsStoreService.RoundTripsSettingsAndFavourites", () => { new SettingsStoreServiceTests().SaveAndLoad_RoundTripsAllSettingsAndFavourites(); return Task.CompletedTask; }),
    ("SettingsStoreService.MissingFileReturnsDefaults", () => { new SettingsStoreServiceTests().Load_WhenFileMissing_ReturnsValidDefaults(); return Task.CompletedTask; }),
    ("SettingsStoreService.CorruptJsonRecoversWithDefaults", () => { new SettingsStoreServiceTests().Load_WhenJsonCorrupted_RecoversWithDefaults(); return Task.CompletedTask; }),
    ("SettingsStoreService.SanitizeResolvesHotkeyConflicts", () => { new SettingsStoreServiceTests().Sanitize_ResolvesHotkeyConflictInHandEditedSettings(); return Task.CompletedTask; }),

    ("FavouritePreset.GeneratesReadableSummaries", () => { new FavouritePresetTests().CreateFavourites_GeneratesReadableSummaries(); return Task.CompletedTask; }),
    ("FavouritePreset.RejectsTriggerConflict", () => { new FavouritePresetTests().ValidateFavouriteLoad_RejectsTriggerConflict(); return Task.CompletedTask; }),
    ("FavouritePreset.AcceptsValidKeyFavourite", () => { new FavouritePresetTests().ValidateFavouriteLoad_AcceptsValidKeyFavourite(); return Task.CompletedTask; }),
    ("FavouritePreset.MousePresetSummaryAndValidation", () => { new FavouritePresetTests().CreateMousePreset_GeneratesReadableSummaryAndValidates(); return Task.CompletedTask; }),

    ("MacroRecorder.RecordsPairedDownUpWithDelays", () => { new MacroRecorderServiceTests().RecordPhysicalKey_RecordsPairedDownUpWithDelays(); return Task.CompletedTask; }),
    ("MacroRecorder.SuppressesAutoRepeatAndOrphanUps", () => { new MacroRecorderServiceTests().RecordPhysicalKey_SuppressesAutoRepeatDownsAndOrphanUps(); return Task.CompletedTask; }),
    ("MacroRecorder.AutoClosesHeldKeysOnStop", () => { new MacroRecorderServiceTests().StopRecording_AutoClosesKeysStillHeldDown(); return Task.CompletedTask; }),
    ("MacroRecorder.RecordsMouseAndAutoClosesHeldButton", () => { new MacroRecorderServiceTests().RecordPhysicalMouse_RecordsPairedDownUpAndAutoClosesHeldButton(); return Task.CompletedTask; }),

    ("MacroPlayback.OncePlaysSequenceAndReleases", () => new MacroPlaybackServiceTests().PlaybackOnce_PlaysSequenceOnceAndReleasesKeys()),
    ("MacroPlayback.RepeatCountPlaysExactIterations", () => new MacroPlaybackServiceTests().PlaybackRepeatCount_PlaysExactNumberOfIterations()),
    ("MacroPlayback.LoopRepeatsUntilStopped", () => new MacroPlaybackServiceTests().PlaybackLoop_RepeatsUntilStoppedAndReleasesKeys()),
    ("MacroPlayback.FocusGatingPausesAndResumes", () => new MacroPlaybackServiceTests().PlaybackFocusGating_PausesUntilTargetWindowFocused()),
    ("MacroPlayback.MouseEventsAndOptionalPositions", () => new MacroPlaybackServiceTests().PlaybackMouseEvents_ReplaysClicksAndOptionalPositions()),

    ("MouseSpamEngine.StartAndStopSendsPairedClicks", () => new MouseSpamEngineServiceTests().StartAndStop_SendsPairedMouseClicksAndReleases()),
    ("MouseSpamEngine.DoubleClickSendsTwoPairs", () => new MouseSpamEngineServiceTests().DoubleClick_SendsTwoClickPairsPerCycle()),
    ("MouseSpamEngine.FixedPositionMovesBeforeClick", () => new MouseSpamEngineServiceTests().FixedPosition_MovesCursorBeforeClicking()),
    ("MouseSpamEngine.FocusGatingPausesUntilFocused", () => new MouseSpamEngineServiceTests().FocusGating_PausesMouseClickingUntilFocused()),

    ("ChangelogService.ParsesNewestFirstAndSkipsDrafts", () => new ChangelogServiceTests().FetchReleasesAsync_ParsesNewestFirstAndSkipsDrafts()),
    ("ChangelogService.EmptyArrayReturnsEmptySuccess", () => new ChangelogServiceTests().FetchReleasesAsync_WhenEmptyArray_ReturnsEmptySuccess()),
    ("ChangelogService.NetworkFailureReturnsFriendlyError", () => new ChangelogServiceTests().FetchReleasesAsync_WhenNetworkFails_ReturnsFriendlyError()),
    ("ChangelogService.RateLimitReturnsFriendlyError", () => new ChangelogServiceTests().FetchReleasesAsync_WhenRateLimited_ReturnsFriendlyError()),
    ("ChangelogService.ParsesMarkdownSections", () => { new ChangelogServiceTests().ParseMarkdownSections_ExtractsCategorizedBullets(); return Task.CompletedTask; })
};

var passed = 0;
var failed = 0;

foreach (var (name, run) in tests)
{
    try
    {
        await run();
        Console.WriteLine($"[PASS] {name}");
        passed++;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"[FAIL] {name}: {ex.Message}");
        failed++;
    }
}

Console.WriteLine();
Console.WriteLine($"Test summary: {passed} passed, {failed} failed, {tests.Length} total.");
return failed == 0 ? 0 : 1;
