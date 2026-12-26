# Slot, preview and preference integration

## Boundaries

Built on `22c8e3f`. The existing Route guard must run before selection changes, deletion, direct writes or a preview pending marker. Inspection and explicitly loading a legacy record remain available. An explicit legacy load starts a legacy session. There is no conversion.

The optional paired thumbnail trial from `49de39f` is restricted to the Editor or a `GOLDFISH_ROUTE_TRIAL` player in batch mode with company `P0Isolation` and the explicit `-withPreview` argument. Normal builds retain their old screenshot, display and delete policy. In the trial a pending marker hides an interrupted pair. Only matching record and PNG byte fingerprints permit display. The project keeps its existing screenshot extension. Missing or invalid proof leaves a placeholder. Old images stay on disk. A preview failure cannot cancel a valid story write. These fingerprints detect stale presentation and do not authenticate user data. User acceptance of how old images should appear and validation of repeated Windows replacement failures remain open. An earlier isolated trial encountered one unexplained ordinary replace failure.

The preference fix from `2a4f44a` applies only to the configuration writer. File access errors produce a Chinese warning and leave the scene transition available. The shared file writer continues to throw. No changes to the serialized record, save location, content files or default scheduler.

## Repeat in a disposable Editor project

Use the [profile-only setup](P8OpeningResume.md) with the exact disposable product `GoldfishP6aCore0444`. Copy the four trial hosts below to the private Assets root alongside YuriJourney and its test dependencies. Keep both redirects installed until all checks complete. Use `-batchmode -force-d3d11 -noaudio -job-worker-count 1 -projectPath <copy> -executeMethod <host>.Begin -p8Profile <fresh-guid-N> -logFile <fresh-log>` without `-quit`. Use one new GUID per group, shared only between the two processes of a group. Profiles use dedicated sibling directories and generated records only. The host adaptations from `31a9626`, `2e17acb` and `1e47cd7` check the product, explicit preview mode where applicable and private paths. The old project directories and actual slots are never test targets.

| Group | Host and extra flags | Observed result |
| --- | --- | --- |
| 1 | [PreferenceTransitionTrial](Editor/PreferenceTransitionTrial.cs) | Locked existing configuration while entering New Game and returning Home. Two warnings, both transitions completed, original bytes preserved, successful retry after unlocking. Shared writer denied the attempted write. Exit 0. |
| 2 | [SlotPreviewTrial](Editor/SlotPreviewTrial.cs) `-withPreview -previewPage6 -proofFaults` | 49 checks passed, including overwrite, cancellation, stale image, missing or changed proof, unavailable camera, interrupted publication and recovery. Exit 0. |
| 2 | [SlotPreviewCold](Editor/SlotPreviewCold.cs) `-withPreview -verifiedPage6` | The four records were readable. Slots 41, 42 and 44 displayed placeholders, 43 displayed the verified 160 × 120 preview. Loading slot 42 reached progress 2. Exit 0. |
| 3 | [RouteSlotTrial](Editor/RouteSlotTrial.cs) `-withPreview -seedLegacy -slotPage7`, then `-withPreview -goldfishYuriRoute -slotPage7` | Generated two pairs. All 8 seed and 38 ownership checks passed. Strict exits 7. |
| 4 | RouteSlotTrial `-seedLegacy -slotPage8`, then `-goldfishYuriRoute -slotPage8` | Same 8 and 38 checks with the legacy thumbnail policy and no proofs. Strict exits 7. |

The 15 files in group 2 had the same aggregate SHA-256 before and after cold load (`E2A5D608DAB38DC2DC994CC32666789B33FF3102D0DD8A078626112C6E8A1DBB`, sorted file names, each followed by one space and its uppercase file SHA-256, LF joined without a trailing newline). Groups 3 and 4 include occupied and empty Save, late confirmations, direct writes, Delete and an explicit legacy load with subsequent legacy writes. The attempted Route overwrite left slot 1, newGame, serialized state and complete file inventory unchanged.

**Diagnostic limit.** Group 3 and 4 launch logs count one error before slot assertions and one at exit. Game Scene references the disabled TestDialogueFile component in an Editor-only folder. Both strict hosts report this error and exit 7. The separate Unity SearchDatabase indexing exception precedes Play. The other hosts have narrower observation boundaries. Their successful exit does not establish an error-free Editor startup. No scene or test component was changed to suppress either finding.

The [Windows comparison after the slot guard](P8WindowsAfterGuard.md) is pinned to `f264a5c`, before these changes. Use a new verified export for any later player. Editor results here do not establish standalone save or restore acceptance.
