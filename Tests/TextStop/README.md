# Stop an owned reveal across TMP destruction

Runtime patch 791e9f098ad44cdd4df59c1149eaa54b601a62fa, base 0f5045ac2bb338462806b7b58704d0df04ce3aa3. Only TextArchitect.Stop changed. Each call snapshots its current coroutine, revokes the field before invoking external code and stops only that coroutine if the TMP host passes Unity's native lifetime check. A destroyed wrapper can still be a managed reference. The null-conditional operator alone would not check native lifetime. No API, text, speed, locale or input policy changed.

Stop is parameterless and still stops the current build. A caller acting for an older operation must validate ownership, as StagePresenter.Cancel does through OwnsBuild. The fix cannot make an unguarded caller identify a stale request. It does not introduce a second owner, clear someone else's build or use StopAllCoroutines.

## Measured scope

Unity 6000.3.8f1, Windows D3D11, hidden silent Editor. These observations are on the Stop-only commit before any separate changes to the session manager. The original pending-exit driver matches the blob from be737adc864a70c79aadad447c64a992f6670138. That branch records failed exits in all three baseline processes. Its ba8879d runtime has the same Assets as 0f5045a.

| Process | Input | Acceptance |
| --- | --- | --- |
| StopExit1 | zh-Hans first, alternating | 6 pending and 1 confirmed exit, 7 clean menu states |
| StopExit2 | English first, alternating | Same, including the original dead-host order at en0 |
| StopExit3 | No destruction-token observers | Same, 7 clean menu states |

StopExit2 en0 saw TMP destroyed, the tmpro getter CLR null, dialogue alive and the pending reveal handle still owned at the manager token. At the next dialogue token, ownership and isBuilding were false. The runner was Cancelled and the session replaced. The next trial was admitted. All three processes completed with zero Play errors. The separate pre-observation Editor SearchDatabase exception and decoder color-primaries warning remain.

In another destruction order the dialogue component was already gone when the manager retired. The existing presenter skips Stop there. The discarded architect may still report a handle, even though its host is gone. This is not evidence of a live coroutine or a retained menu session. The general exception-safe session reset, stale manager and detached resume protections remain Core responsibilities.

StopProof completed four game entries with no Play errors. With both actual language selections, Natasha 291 / 288 reached and held Confirm with the same text. A private TMP label tested duplicate Stop, a surviving unrelated coroutine on that host, normal completion, append, forced completion, and a second Stop after the native object was destroyed. Separate live cases rebuilt the exact current text with a new coroutine on the same architect. Retiring the old step, repeating cancellation, and trying stale stage confirmation and acceleration all left the replacement handle intact. This replacement is an explicitly constructed ownership test, not an authored story event.

The existing staged FlowerTrial completed 87 checks without Play errors. Answers 0 and 1 reached result lines 20 and 24 respectively, then parent line 28, each with two history records. This is a Chinese choice fixture. The bilingual coverage above uses the video segment.

## Reproduce

Use a non-Git disposable copy of the runtime pin with Assets, Packages and ProjectSettings. Exclude Appdata and gameData and use empty private stores. Configure company P0Isolation, product GoldfishP6aMedia661 and a distinct application ID. Never target the main checkout. Home uses the normal disposable configuration. No player slots are needed. Copy this directory's PendingExit.cs to the private Assets root. Use one fresh Editor per invocation with -batchmode -noaudio -force-d3d11 -job-worker-count 2 -projectPath <copy> -executeMethod <method> -logFile <distinct path>. No -quit or -nographics.

1. PendingExit.Begin without additional flags, then -englishFirst, then -withoutTokens. The existing StageSample.Video uses the actual two-line Natasha sample, with Home requested as soon as the reveal and video are pending. The seventh entry in each process waits for normal confirmation.
2. Copy StopProof.cs and the existing Tests/Editor/FlowerTrial.cs to the private Assets root. Run StopProof.Begin, then FlowerTrial.Begin with -runnerStage. The original measurement used an existing test copy with dormant earlier drivers and the presentation kit. 189 selected inputs and 31 kit files matched their Git blobs. No provider ran.
3. Run `python -B Check.py StopExit1.txt StopExit2.txt StopExit3.txt StopProof1.txt StopFlower1.txt` from here or pass the corresponding full logs. SHA256.txt records the original log hashes. A clean exit alone does not pass this check. At least one observed dead-host retirement with a live dialogue and an owned reveal is required across the token runs. If the order is absent, include additional fresh token runs to cover it.
