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
    ("SpamEngineService.HoldModeSendsSingleKeyDownAndReleases", () => new SpamEngineServiceTests().HoldMode_SendsSingleKeyDownAndReleasesOnStop()),
    ("SpamEngineService.HoldModeFocusGatingReleasesAndReHolds", () => new SpamEngineServiceTests().HoldMode_FocusGating_ReleasesOnFocusLossAndReHoldsOnFocusRegain()),

    ("SettingsStoreService.RoundTripsSettingsAndFavourites", () => { new SettingsStoreServiceTests().SaveAndLoad_RoundTripsAllSettingsAndFavourites(); return Task.CompletedTask; }),
    ("SettingsStoreService.MissingFileReturnsDefaults", () => { new SettingsStoreServiceTests().Load_WhenFileMissing_ReturnsValidDefaults(); return Task.CompletedTask; }),
    ("SettingsStoreService.CorruptJsonRecoversWithDefaults", () => { new SettingsStoreServiceTests().Load_WhenJsonCorrupted_RecoversWithDefaults(); return Task.CompletedTask; }),
    ("SettingsStoreService.SanitizeResolvesHotkeyConflicts", () => { new SettingsStoreServiceTests().Sanitize_ResolvesHotkeyConflictInHandEditedSettings(); return Task.CompletedTask; }),

    ("FavouritePreset.GeneratesReadableSummaries", () => { new FavouritePresetTests().CreateFavourites_GeneratesReadableSummaries(); return Task.CompletedTask; }),
    ("FavouritePreset.RejectsTriggerConflict", () => { new FavouritePresetTests().ValidateFavouriteLoad_RejectsTriggerConflict(); return Task.CompletedTask; }),
    ("FavouritePreset.AcceptsValidKeyFavourite", () => { new FavouritePresetTests().ValidateFavouriteLoad_AcceptsValidKeyFavourite(); return Task.CompletedTask; }),
    ("FavouritePreset.MousePresetSummaryAndValidation", () => { new FavouritePresetTests().CreateMousePreset_GeneratesReadableSummaryAndValidates(); return Task.CompletedTask; }),
    ("FavouritePreset.HoldPresetsGenerateReadableSummaries", () => { new FavouritePresetTests().HoldPresets_GenerateReadableHoldSummaries(); return Task.CompletedTask; }),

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
    ("MouseSpamEngine.HoldModeSendsSingleMouseDownAndReleases", () => new MouseSpamEngineServiceTests().HoldMode_MovesCursorIfFixed_SendsSingleMouseDownAndReleasesOnStop()),
    ("MouseSpamEngine.HoldModeFocusGatingReleasesAndReHolds", () => new MouseSpamEngineServiceTests().HoldMode_FocusGating_ReleasesOnFocusLossAndReHoldsOnFocusRegain()),

    ("ChangelogService.ParsesNewestFirstAndSkipsDrafts", () => new ChangelogServiceTests().FetchReleasesAsync_ParsesNewestFirstAndSkipsDrafts()),
    ("ChangelogService.EmptyArrayReturnsEmptySuccess", () => new ChangelogServiceTests().FetchReleasesAsync_WhenEmptyArray_ReturnsEmptySuccess()),
    ("ChangelogService.NetworkFailureReturnsFriendlyError", () => new ChangelogServiceTests().FetchReleasesAsync_WhenNetworkFails_ReturnsFriendlyError()),
    ("ChangelogService.RateLimitReturnsFriendlyError", () => new ChangelogServiceTests().FetchReleasesAsync_WhenRateLimited_ReturnsFriendlyError()),
    ("ChangelogService.ParsesMarkdownSections", () => { new ChangelogServiceTests().ParseMarkdownSections_ExtractsCategorizedBullets(); return Task.CompletedTask; }),

    ("SettingsStoreService.MigratesSchemaV1ToV2", () => { new SettingsStoreServiceTests().SchemaV1_MigratesToV2_PreservingGeneralSettingsAndPopulatingProfileCollections(); return Task.CompletedTask; }),
    ("SettingsStoreService.RoundTripsV2ProfilesAndAssociations", () => { new SettingsStoreServiceTests().SaveAndLoad_RoundTripsV2PlatformsProfilesAndAssociations(); return Task.CompletedTask; }),
    ("SettingsStoreService.RoundTripsHoldMode", () => { new SettingsStoreServiceTests().SaveAndLoad_RoundTripsHoldModeAcrossGeneralProfilesAndFavourites(); return Task.CompletedTask; }),

    ("ApplicationDetection.ResolvesFriendlyNames", () => { new ApplicationDetectionTests().Resolver_RecognizesFriendlyNamesForBrowsersCloudAndGames(); return Task.CompletedTask; }),
    ("ApplicationDetection.IdentifiesMultiGamePlatforms", () => { new ApplicationDetectionTests().Resolver_IdentifiesMultiGamePlatformsReliably(); return Task.CompletedTask; }),
    ("ApplicationDetection.RetainsExternalAppOnSelfFocusAndClose", () => { new ApplicationDetectionTests().DetectionService_RetainsLastExternalApp_WhenOwnWindowFocusedOrWindowCloses(); return Task.CompletedTask; }),
    ("ApplicationDetection.IgnoresExplorerOverlaysAllowsFolderWindows", () => { new ApplicationDetectionTests().Resolver_IgnoresExplorerShellOverlays_ButAllowsRealFileExplorer(); return Task.CompletedTask; }),
    ("ApplicationDetection.UnifiesAllGeForceNowProcesses", () => { new ApplicationDetectionTests().Resolver_UnifiesAllGeForceNowProcesses(); return Task.CompletedTask; }),
    ("ProfileManager.MatchesGeForceNowStreamerToLauncher", () => { new ApplicationDetectionTests().ProfileManager_MatchesGeForceNowStreamerToLauncherPlatform(); return Task.CompletedTask; }),

    ("ProfileManager.NativeAppUniqueAndMultipleMatching", () => { new ProfileManagerServiceTests().NativeApp_AutoMatchesWhenUnique_AndPromptsWhenMultipleProfilesExist(); return Task.CompletedTask; }),
    ("ProfileManager.MultiGamePlatformRequiresSelectionOrTitleRule", () => { new ProfileManagerServiceTests().MultiGamePlatform_NeverSilentlyAutoSelectsWithoutTitleRule(); return Task.CompletedTask; }),
    ("ProfileManager.ReusesPresetAcrossPlatformsAndForks", () => { new ProfileManagerServiceTests().ReusePresetAcrossPlatforms_SharesConfigurationWithoutDuplication_AndCanFork(); return Task.CompletedTask; }),
    ("ProfileManager.SessionOnlyExcludedUntilSavedPermanently", () => { new ProfileManagerServiceTests().SessionOnlyProfile_IsExcludedFromPersistence_UntilSavedPermanently(); return Task.CompletedTask; }),
    ("ProfileEditor.IsCreateNewModeIsReadWriteAndToggles", () => { new ProfileManagerServiceTests().ProfileEditorViewModel_IsCreateNewMode_IsReadWriteAndTogglesCleanly(); return Task.CompletedTask; }),
    ("ProfileEditor.IconChoiceItemNotifiesPreviewUpdates", () => { new ProfileManagerServiceTests().IconChoiceItem_RaisesPropertyChangedForPreviewImageAndCacheFile(); return Task.CompletedTask; }),
    ("MainViewModel.ManageProfilesListsOpensDeletesPersists", () => { new ProfileManagerServiceTests().MainViewModel_ManageProfilesListsOpensDeletesAndPersists(); return Task.CompletedTask; }),
    ("MainViewModel.CopyAndMovePresetsFromGeneral", () => { new ProfileManagerServiceTests().MainViewModel_CopyAndMovePresetsFromGeneral_AndCopyOnCreate(); return Task.CompletedTask; }),

    ("IconService.ImportsAndNormalizesCustomIcon", () => { new IconServiceTests().ImportCustomIcon_NormalizesToCache_AndPersistsLocally(); return Task.CompletedTask; }),
    ("IconService.CompositesTopLeftPlatformOverlay", () => { new IconServiceTests().ComposeOverlay_DrawsPlatformOverlayInTopLeftCorner_AndCreatesCompactShareIcon(); return Task.CompletedTask; }),

    ("PresetShare.OfflineRoundTripReconstructsAllAndIcon", () => { new PresetShareServiceTests().ExportAndImport_RoundTripsAllConfigurationMacrosFavouritesAndIconOffline(); return Task.CompletedTask; }),
    ("PresetShare.RejectsMalformedTamperedOversizedAndUnsupported", () => { new PresetShareServiceTests().ImportCode_RejectsMalformedTamperedOversizedAndUnsupportedVersions(); return Task.CompletedTask; }),
    ("PresetShare.OmitsOversizedIconGracefully", () => { new PresetShareServiceTests().ExportProfile_OmitsOversizedIconGracefully(); return Task.CompletedTask; }),
    ("PresetShare.PreservesHoldModes", () => { new PresetShareServiceTests().ExportAndImport_PreservesKeyboardAndMouseHoldModes(); return Task.CompletedTask; }),

    ("OnlineDiscovery.AggregatesGameSearchAndMultipleIcons", () => new OnlineSearchAndSuggestionsTests().OnlineGameSearch_AggregatesProvidersAndMultipleIcons()),
    ("OnlineDiscovery.OfflineSearchReturnsFriendlyWarning", () => new OnlineSearchAndSuggestionsTests().OnlineGameSearch_WhenOffline_ReturnsFriendlyWarning()),
    ("OnlineDiscovery.SuggestionsProvideSourcesAndHonestLabels", () => new OnlineSearchAndSuggestionsTests().OnlinePresetSuggestions_ReturnsSourceLinksAndHonestVerificationLabels()),

    ("MainViewModel.GeneralAndProfilesStayIndependentAcrossRestart", () => { new MainViewModelTests().GeneralAndFocusedAppProfiles_StayIndependentAndPersistAcrossRestart(); return Task.CompletedTask; }),
    ("MainViewModel.RenameAllFavouritesAndInspectDetails", () => { new MainViewModelTests().RenameFavourites_SyncsMacroName_AndLoadFavouritePopulatesDetails(); return Task.CompletedTask; }),

    ("PresetDetailFormatter.KeyboardRepeatAndHoldDetails", () => { new PresetDetailFormatterTests().KeyboardRepeatAndHold_FormatClearButtonHoldAndGapDetails(); return Task.CompletedTask; }),
    ("PresetDetailFormatter.MouseSingleDoubleAndHoldDetails", () => { new PresetDetailFormatterTests().MouseSingleDoubleAndHold_FormatClearButtonHoldGapAndCoordinates(); return Task.CompletedTask; }),
    ("PresetDetailFormatter.MacroStepsComputesHoldsGapsAndOverlaps", () => { new PresetDetailFormatterTests().MacroSteps_ComputesExactHoldDurationsGapsAndOverlaps(); return Task.CompletedTask; }),

    ("MacroStepEditor.ClampGapEnforcesSixtySecondLimit", () => { new MacroStepEditorServiceTests().ClampGapMs_EnforcesZeroToSixtySecondLimit(); return Task.CompletedTask; }),
    ("MacroStepEditor.EditGapAndButtonsRoundTrips", () => { new MacroStepEditorServiceTests().EditGapAndButtons_RebuildsAccurateEventsAndRoundTrips(); return Task.CompletedTask; }),
    ("MacroStepEditor.ZeroMsGapOrdersUpBeforeDown", () => { new MacroStepEditorServiceTests().ZeroMsGap_OrdersPreviousUpBeforeNextDown(); return Task.CompletedTask; }),
    ("MacroStepEditor.OverlapPreservationAndOverride", () => { new MacroStepEditorServiceTests().OverlapPreservation_AndManualGapOverride(); return Task.CompletedTask; }),
    ("MainViewModel.EditSavedMacroAndRecordingEvents", () => { new MainViewModelTests().EditSavedMacro_AndRecordingLifecycleEvents_WorkCleanly(); return Task.CompletedTask; }),
    ("MainViewModel.FavouriteFilterViewDefaultsToAllAndFilters", () => { new MainViewModelTests().FavouriteFilterView_DefaultsToAllAndFiltersByKind(); return Task.CompletedTask; }),
    ("MainViewModel.MultiActiveAndPerPresetHotkeysRunConcurrently", () => { new MainViewModelTests().MultiActiveAndPerPresetHotkeys_RunMultiplePresetsConcurrentlyAndStopOnEmergency(); return Task.CompletedTask; }),
    ("MainViewModel.PerPresetHotkeyValidationAndPersistence", () => { new MainViewModelTests().PerPresetHotkey_RejectsEmergencyStopAndTargetKeyConflicts_AndPersistsAcrossRestart(); return Task.CompletedTask; }),

    ("Theme.BuiltInThemesMeetWcagAa", () => { new ThemeTests().BuiltInThemes_ExistHaveAllValidTokensAndMeetWcagAa(); return Task.CompletedTask; }),
    ("Theme.ColorMathHsvAndDeriveOverrides", () => { new ThemeTests().ColorMath_HsvRoundTripsAndDerivesDependentTokens(); return Task.CompletedTask; }),
    ("Theme.BuildAiPromptContainsAllTokensAndNoForbiddenNames", () => { new ThemeTests().BuildAiThemePrompt_IncludesAllTokensAndZeroForbiddenNames(); return Task.CompletedTask; }),
    ("Theme.ParseAiResponseFormatsAndFallbacks", () => { new ThemeTests().ParseAiThemeResponse_SupportsMultipleFormatsFallbacksAndRejectsEmpty(); return Task.CompletedTask; }),
    ("Theme.SettingsStoreRoundTripsAndSanitizes", () => { new ThemeTests().SettingsStoreService_RoundTripsAndSanitizesCustomThemes(); return Task.CompletedTask; }),
    ("Theme.MainViewModelLifecycleAndPersistence", () => { new ThemeTests().MainViewModel_SwitchesSavesEditsDeletesAndPersistsThemes(); return Task.CompletedTask; }),

    ("MacroRecorder.ExactPathThrottlesMovesCapturesScrollsAndDrags", () => { new MacroRecorderServiceTests().ExactPathMode_ThrottlesMovesAndCapturesScrollsAndDrags(); return Task.CompletedTask; }),
    ("MacroRecorder.ActionsOnlyIgnoresMovesAndSupportsWindowRelative", () => { new MacroRecorderServiceTests().ActionsOnlyMode_IgnoresCursorMovesButCapturesScrollAndWindowRelative(); return Task.CompletedTask; }),
    ("MacroRecorder.PauseResumeExcludesPausedDuration", () => { new MacroRecorderServiceTests().PauseAndResume_ExcludesPausedDurationAndIgnoresInputsWhilePaused(); return Task.CompletedTask; }),
    ("MacroPlayback.MoveDragScrollAndWindowRelativeDispatch", () => new MacroPlaybackServiceTests().PlaybackMoveDragScrollAndWindowRelative_DispatchesAccurately()),
    ("MacroPlayback.PlaybackSpeedScalesDuration", () => new MacroPlaybackServiceTests().PlaybackSpeed_ScalesMacroDuration()),
    ("InputSender.VirtualDesktopAbsoluteHandlesNegativeOrigin", () => { new MacroPlaybackServiceTests().VirtualDesktopAbsolute_HandlesNegativeMultiMonitorOrigin(); return Task.CompletedTask; }),
    ("MacroStepEditor.AdvancedMouseStepsRoundTrip", () => { new MacroStepEditorServiceTests().AdvancedMouseSteps_ExtractAndRebuildDoubleClickDragMovePathAndScroll(); return Task.CompletedTask; }),
    ("SettingsStoreService.RoundTripsAdvancedMouseActionsSpeedAndHotkeys", () => { new SettingsStoreServiceTests().SaveAndLoad_RoundTripsAdvancedMouseActionsSpeedAndRecordingHotkeys(); return Task.CompletedTask; }),
    ("PresetShare.PreservesAdvancedMouseMacroActionsAndSpeed", () => { new PresetShareServiceTests().ExportAndImport_PreservesAdvancedMouseMacroActionsAndSpeed(); return Task.CompletedTask; }),
    ("MainViewModel.RecordingHotkeysPauseResumeAndSpeed", () => { new MainViewModelTests().RecordingHotkeysPauseResumeAndPlaybackSpeed_WorkAndPersist(); return Task.CompletedTask; }),

    ("PresetOverlap.NonOverlappingTwoMouseAndOneKeyboard", () => { new PresetOverlapTests().NonOverlappingTwoMouseAndOneKeyboard_ReturnsNoConflict(); return Task.CompletedTask; }),
    ("PresetOverlap.OverlappingMousePresets", () => { new PresetOverlapTests().OverlappingMousePresets_DetectsLeftClickConflict(); return Task.CompletedTask; }),
    ("PresetOverlap.OverlappingKeyboardPresets", () => { new PresetOverlapTests().OverlappingKeyboardPresets_DetectsSpaceConflict(); return Task.CompletedTask; }),
    ("PresetOverlap.MacroOverlappingKeyboardAndMouse", () => { new PresetOverlapTests().MacroOverlappingKeyboardAndMouse_ReportsAllExistingPresetsAndInputs(); return Task.CompletedTask; }),
    ("PresetOverlap.MacroScrollOverlap", () => { new PresetOverlapTests().MacroScrollOverlap_DetectsVerticalScrollConflict(); return Task.CompletedTask; }),
    ("PresetOverlap.ScopedReleaseLeavesOthersHeld", () => new PresetOverlapTests().ScopedRelease_StoppingOneConcurrentEngineLeavesOthersHeld()),
    ("MainViewModel.MultiActiveSameHotkeyRunsAllThree", () => { new MainViewModelTests().MultiActiveSameHotkey_RunsTwoMouseAndOneKeyboardSimultaneouslyAndTogglesOffTogether(); return Task.CompletedTask; }),
    ("MainViewModel.MultiActiveOverlapResolutionChoices", () => { new MainViewModelTests().MultiActiveOverlap_BlocksSelectionAndAppliesKeepExistingKeepIncomingKeepNoneAndCancel(); return Task.CompletedTask; }),
    ("MainViewModel.RuntimeOverlapOnHotkeyAndMacroEdit", () => { new MainViewModelTests().RuntimeOverlapOnHotkeyAndMacroEdit_BlocksExecutionAndResolvesCleanly(); return Task.CompletedTask; })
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
