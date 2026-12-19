# MULTIPLAYER MIGRATION PROGRESS LEDGER
**Target:** Unity 6000.5.4f1 | Windows 64-bit | 4-Player Co-op Listen Server (NGO 2.x + Unity Services Relay)

## RESUME POINTER (READ THIS FIRST ON SESSION START)
- **Active Sprint:** Sprint 4 - World Systems & Social Sync
- **Current Task:** [TODO] RECIPE-1e runtime validation in Play Solo and Host + Client
- **Last Completed File:** `Assets/Tests/RecipePlayMode.meta`
- **Next Action:** Run the recipe verification matrix with disposable progress in a licensed Unity Editor session.
- **Recipe Runtime Blocker:** The disposable Unity 6000.5.4f1 batch launch could not establish Licensing Client IPC, timed out, and logged `com.unity.editor.headless` missing. Play Mode and MPPM remain pending.
- **Other Pending Verification:** Verify AUDIO-BGM-1, BF-14, and BF-15 in Unity Play Mode and MPPM. Separate approval is required to gate central Tab/Escape handling in Assets/UIManager/UIManager.cs.
- **Known Blockers / Unity Editor Manual Steps Pending:** Attach `PlaceableNetworkBridge`, `TimeManagerNetworkBridge`, and `ShopNetworkBridge` to `WorldNetworkBridges` in `Main.unity`; create `Bed_Network.prefab` & `CraftingTable_Network.prefab` and register in `GameNetworkPrefabs.asset`; configure `ItemData.placeableType` for Bed, Chest, and CraftingTable items.
- **Post-Merge Bug Audit (2026-12-12):** Last done: `BF-13` (2026-12-17: per-player house / store / mine transitions in co-op via local additive areas, S5-T1 scope; awaits an MPPM Host + Client test), `BF-12` (placed Bed = house bed flow + co-op Sleep Vote UI) and `BF-11` (mine transitions); both await a Play Mode test. Bugs `BF-1`..`BF-15` are listed in `POST-MERGE BUG AUDIT` below. Check the task's **Owner** before picking it up, and log every fix in `FILE MODIFICATION LOG` with its `BF-x` ID.

## SPRINT OVERVIEW (5-SPRINT ROADMAP)
- [DONE] **Sprint 1:** Packages, Core Session (Solo / Relay Host / Join Code), Player Movement, Camera, Stamina, Money, InteractController, Minimap
- [DONE] **Sprint 2:** Per-Player Inventory, Hotbar, Chest (with Anti-Race Lock), ShippingBin
- [DONE] **Sprint 3:** Server-Authoritative Farming (SoilManager, CropTile, Tree, Rock, ItemDropSpawner, WorldItem)
- [TODO] **Sprint 4:** TimeManager (Sleep Vote), ShopNPC (Seed Sync), CraftingTable, RanchManager, FishingController
- [TODO] **Sprint 5:** Multi-Area Interior Transitions (No Scene Reload), Host-Client Multi-Player SaveManager, Final Cleanup

## SPRINT 1 GRANULAR TASK GRAPH
- [DONE] **S1-T1:** Update `Packages/manifest.json` (`com.unity.netcode.gameobjects`, `com.unity.services.multiplayer`, `com.unity.multiplayer.playmode`)
- [DONE] **S1-T2:** Create `Assets/Scripts/Networking/Core/NetworkSessionService.cs` (Solo `127.0.0.1`, Relay Host Join Code, Relay Client Join, Windows `runInBackground`)
- [DONE] **S1-T3:** Create `Assets/Scripts/Networking/Core/NetworkPlayerRegistry.cs` (Track `clientId` -> `PlayerNetworkAvatar` & spawn slots `0..3`)
- [DONE] **S1-T4:** Create `Assets/Scripts/Networking/UI/NetworkBootstrapUI.cs` (Runtime overlay: Play Solo / Host Co-op / Join Co-op + Copy Code)
- [DONE] **S1-T5:** Create `Assets/Scripts/Networking/Player/PlayerNetworkAvatar.cs` (Owner vs Remote component toggling, facing direction sync)
- [DONE] **S1-T6:** Refactor `Assets/Scripts/PlayerMovement.cs` (Remove destructive `DontDestroyOnLoad` singleton, gate input by `IsOwner`, keep local `instance` bridge)
- [DONE] **S1-T7:** Refactor `Assets/Scripts/PlayerStamina.cs` & `Assets/Scripts/ShopNMoney/PlayerMoney.cs` (`NetworkVariable` + `ServerRpc` + owner UI events)
- [DONE] **S1-T8:** Refactor `Assets/Scripts/CameraFollow.cs`, `Assets/Scripts/InteractController.cs` (fix null camera fallback), & `Assets/Scripts/UI/Minimap/MinimapUI.cs` (track all players)
- [DONE] **S1-T9:** Configure `NetworkManager` / `Player` prefab wiring & run final Sprint 1 compile/syntax audit

## SPRINT 2 GRANULAR TASK GRAPH
- [ ] **S2-T1:** Create `Assets/Scripts/Networking/Inventory/InventoryNetworkBehaviour.cs` (NetworkList<InventorySlotNetworkData> + ServerRpc transfer)
- [ ] **S2-T2:** Create `Assets/Scripts/Networking/Inventory/InventorySlotNetworkData.cs` (FixedString64Bytes for itemId, ushort amount)
- [ ] **S2-T3:** Refactor `Assets/Scripts/Hotbar/HotbarController.cs` (bind to InventoryNetworkBehaviour, remove Inventory.Instance dependency)
- [ ] **S2-T4:** Create `Assets/Scripts/Networking/Containers/ChestNetworkBehaviour.cs` (Server-authoritative with anti-race lock: NetworkVariable<bool> IsOpen, NetworkVariable<ulong> CurrentUser)
- [ ] **S2-T5:** Refactor `Assets/Scripts/Inventory/Chest.cs` (inject [MP-HOOK] to redirect to ChestNetworkBehaviour)
- [ ] **S2-T6:** Create `Assets/Scripts/Networking/Containers/ShippingBinNetworkBehaviour.cs` (per-player pending shipments, ServerRpc ShipItem)
- [ ] **S2-T7:** Refactor `Assets/Scripts/ShopNMoney/ShippingBin.cs` (inject [MP-HOOK] to redirect to ShippingBinNetworkBehaviour)
- [ ] **S2-T8:** Update `Assets/Scripts/Inventory/InventoryUI.cs` & `Assets/Scripts/Inventory/ChestUI.cs` (bind to NetworkBehaviour, null-safe inspector fields per Rule D)
- [ ] **S2-T9:** Sprint 2 compile/syntax audit + Play Solo verification

## GAMEPLAY AUDIO
- [DONE] **AUDIO-BGM-1 (Owner: Codex, approved execution, Small):** Play one local background track during ready gameplay sessions.
  - [DONE] **AUDIO-BGM-1a:** Integrate music playback in SFXManager.
  - [DONE] **AUDIO-BGM-1b:** Author the background music settings script.
  - [DONE] **AUDIO-BGM-1c:** Verify or create the settings script metadata.
  - [DONE] **AUDIO-BGM-1d:** Author the Resources settings asset.
  - [DONE] **AUDIO-BGM-1e:** Verify or create the settings asset metadata.
  - **Verification:** Unity Roslyn C# compilation passed for the Editor and Windows development-player settings. For the player check, the cached response file was supplemented with current runtime scripts. Each compile reported 89 warnings outside the audio changes. Unity import data confirmed the supplied clip GUID and file ID. Play Mode, MPPM, and a Windows player build are pending.

## LOCAL RECIPE PROGRESSION
- [DOING] **RECIPE-1 (Owner: Codex, approved execution, Large):** Notify the recipient once per newly learned recipe from a pickup or scroll.
  - [DONE] **RECIPE-1a:** Confirmed Play Solo starts a listen host. Spawned pickup uses the player's `InventoryNetworkBridge`. Main uses `Assets/Prefabs/COT TRUYEN/RecipeNotification.prefab`; `Player_Network` inherits `RecipeScrollUsage` and binds the scene hotbar through the owner bridge.
  - [DONE] **RECIPE-1b:** Implement and checkpoint each affected source file.
    - [DONE] **RECIPE-1b1:** Enable notifications for new ingredient unlocks.
    - [DONE] **RECIPE-1b2:** Credit successful world pickups through the owner inventory bridge.
    - [DONE] **RECIPE-1b3:** Call the credit path from the successful world pickup branch.
    - [DONE] **RECIPE-1b4:** Read and consume the local owner's selected scroll.
    - [DONE] **RECIPE-1b5:** Preserve notification batches and subscription lifecycle.
  - [DONE] **RECIPE-1c:** Add focused regression tests and Unity metadata.
  - [DONE] **RECIPE-1d:** Unity Roslyn compilation passed for the Editor and Windows development-player settings with 0 errors and 90 warnings each. The focused test source also compiled against cached Unity and NUnit references. A standalone harness using the production recipe, scroll, and popup code with Unity and Netcode stand-ins passed 7 assertions. It exercised silent initialization, alternative ingredients, two-recipe batching, queueing, replay, remote scroll rejection, and one selected scroll consumed with one notification. Unity import, Netcode post-processing, the Unity test runner, and rendered UI verification remain pending.
  - [TODO] **RECIPE-1e:** Validate Play Solo and Host + Client with disposable progress.

| Runtime case | Expected result | Play Solo | Co-op Host acts | Co-op Client acts |
|--------------|-----------------|-----------|------------------|-------------------|
| Last ingredient from spawned drop | Recipient adds one recipe and sees one panel entry. Other peer gets zero. | NOT RUN | NOT RUN | NOT RUN |
| New selected scroll | Recipient adds one recipe and sees one panel entry. Selected stack goes from 2 to 1. Other slot and peer counts stay the same. | NOT RUN | NOT RUN | NOT RUN |
| Re-pickup and known scroll | Zero new book entries and notifications. Known scroll stays at 1. | NOT RUN | NOT RUN | NOT RUN |
| Full inventory denies pickup | Drop remains and both books and panels stay unchanged. | NOT RUN | NOT RUN | NOT RUN |
| Two unlocks together | Recipient gets two book entries and two entries in one panel. Other peer gets zero. | NOT RUN | NOT RUN | NOT RUN |
| Both players learn the same recipe independently | Each learns it once and sees only their own entry. | N/A | NOT RUN | NOT RUN |

## VERIFIED RUNTIME HOTFIXES
- [DONE] **HF-1:** Guard owner-only facing writes and bind local avatar camera in `PlayerNetworkAvatar.cs`
- [DONE] **HF-2:** Normalize network player spawn depth in `NetworkPlayerRegistry.cs`
- [DONE] **HF-3:** Keep owner movement avatar on the gameplay plane in `PlayerMovement.cs`
- [DONE] **HF-4:** Rebind `CameraFollow` when its target is absent or inactive
- [DONE] **HF-5:** Resolve active local crafting inventory and guard null recipe/grid references
- [DONE] **HF-6:** Handle server-wide client connections and spawn/adopt one player object per client; reserve host slot 0 and reset registry state on respawn
- [DONE] **HF-7:** Add unspawned-bridge `Debug.LogWarning` diagnostics, `NetworkListEvent.EventType.Full`/removal handling, and non-silent multiplayer gating in `FarmInputController`, `SoilManagerNetworkBridge`, and `WorldResourceNetworkBridge`
- [DONE] **HF-8:** Sync `NetworkBootstrapUI` `Players: X/4` HUD via `NetworkPlayerRegistry` `NetworkVariable<int>` (`ActivePlayerCount`) across Host, Clients, and Play Solo
- [DONE] **HF-9:** Activate `joinCodeDisplayPanel` (`ShowClientSessionHud`) on `Client-1`..`Client-3` in `OnLocalClientConnected` for both Relay Join Code and Local IP sessions

## POST-MERGE BUG AUDIT (2026-12-12, AFTER PR #49/#50 MERGED `feature/multiplayer` INTO `main`)
Static code review by KienVu on `main` @ `8dfec67d` (not yet verified in Play Mode). Compile state: 0 errors, warnings only.
Workflow per fix: set the task to `[DOING]` → fix → set `[DONE]` + append a `BF-x` row to `FILE MODIFICATION LOG`.

### Breaks Singleplayer / Play Solo
- [DONE] **BF-1 (Owner: KienVu):** `MinimapUI.LateUpdate` calls `UpdateIcon(localPlayer, mapView)` (line 70) after S1-T8c removed the `playerIcon` field → the player icon never moves; the whole map `RawImage` is offset/hidden instead (the world map panel slides with the player). File: `Assets/Scripts/UI/Minimap/MinimapUI.cs`. **Fix (2026-12-12, compile-checked, awaiting Play Solo re-test):** restored the `playerIcon` field and re-linked it in `Main.unity` (corner minimap → `Canvas/Minimap/MapView/PlayerIcon`, world map → `Canvas/WorldMap/WorldMapView/WorldMapPlayerIcon`).
- [TODO] **BF-2 (Owner: TBD):** The calendar derives from `TimeManager.totalDaysElapsed` (line 48), but `GameTimeData` only saves `currentHour`/`currentDay`/`currentSeason` (`SaveManager.cs` lines 146, 267) → after loading a save, the first new day resets the date to the start date and the season to Spring (the season map flips back too). Files: `TimeManager.cs`, `GameTimeData.cs`, `SaveManager.cs`
- [TODO] **BF-3 (Owner: TBD):** Money is never persisted: `SaveData` has no money field and `PlayerMoney.LoadMoney()` has no caller, while the server resets `_currentMoney` to `startingMoney` on spawn (`PlayerMoney.cs` line 47) → money returns to 500 on every launch. Files: `SaveData.cs`/`PlayerData.cs`, `SaveManager.cs`, `PlayerMoney.cs`
- [DONE] **BF-4 (Owner: KienVu):** `Assets/Scenes/Mine.unity` is missing from Build Settings (`EditorBuildSettings.asset` lists only Main, indoor, Store_Indoor, Fish_Indoor) → `MineEntrance.EnterMine` `SceneManager.LoadScene("Mine")` (line 97) fails, even in the Editor. **Fix (2026-12-12):** KienVu added `Assets/Scenes/Mine.unity` to Build Settings (`ProjectSettings/EditorBuildSettings.asset`). Once the mine loaded, the avatar was lost on entering it → see BF-11.

### Multiplayer Only
- [TODO] **BF-5 (Owner: TBD, multiplayer scope):** `PlayerStamina` raises the static `onStaminaChanged`/`onStateStaminaChanged` events for every avatar (lines 155-162) without the `IsOwner` filter used in `PlayerMoney.OnMoneyChangedInternal` → `StaminaUI` shows remote players' stamina, and `PlayerMovement.HandleStateChanged` halves the local speed when a remote player is exhausted.
- [TODO] **BF-6 (Owner: TBD, multiplayer scope):** `AreaSwitch.OnTriggerEnter2D` (line 34) only checks the `Player` tag; remote avatars keep a Dynamic `Rigidbody2D` + `Player` tag → when a remote player walks into a door, the local machine saves and loads the interior scene. `TreeFade` has the same tag-only check (visual only). **Door part fixed with BF-7** (`AreaSwitch` ignores non-local avatars); `TreeFade` remains.
- [DONE] **BF-12 (Owner: KienVu, extends S4-T1):** The placed Bed item (`Bed_Network.prefab`, `PlaceableStructure`) skips the house bed flow: pressing E / right-click sleeps (or votes) instantly with no Y/N prompt, no fade and no wake-up point. In co-op the Sleep Vote has no feedback (`OnSleepVoteChanged` has no listener), a voter can still walk around and cannot cancel, and the day jumps before any fade. Since co-op blocks the house until S5-T1, the placed bed is the only bed online. **Fix (code done 2026-12-12, compile-checked, awaiting Play Mode test):** `Bed_Network.prefab` has a `WakeupPoint` child (1x1 trigger at the foot of the bed, same setup as the house bed) carrying `Bed`; `PlaceableStructure` ignores E / right-click for such beds. On the farm (Play Solo and co-op) Y = Sleep Vote: the player lies in bed (movement locked) and sees "Đang chờ mọi người đi ngủ... (ready/required)", N gets up and withdraws the vote. When every player is in bed, the server sends `BeginSleepClientRpc` (all beds in use fade to black), waits `_sleepFadeOutSeconds` (2.5 s), advances the day, and `NotifySleepCompletedClientRpc` wakes everyone at their wake-up point with the house bed greeting. The house bed (`indoor.unity`, no bridge there) keeps its offline sequence. Test: Play Solo → place the Bed → walk to its foot → Y → next morning; co-op 2 players → one sleeps (1/2), the other sleeps → both fade and wake; N while waiting cancels (back to 0/2).

### Needs Play Mode Verification (High Risk)
- [DONE] **BF-7 (Owner: KienVu, overlaps S5-T1):** Confirmed in Play Solo by KienVu (2026-12-12): entering a house deletes the player and the game freezes in the interior scene. **Fix (code done 2026-12-12, compile-checked, awaiting Play Solo re-test):** doors load through the new `NetworkSceneTransition` (server → `NetworkSceneManager.LoadScene(Single)`), avatars spawn with `destroyWithScene = false`, and the persistent `NetworkBootstrapUI` adopts the reloaded `Main.unity` UI (lobby hidden, session HUD restored; also fixes dead lobby buttons after Disconnect). Interim rule until S5-T1: scene changes are allowed only in Play Solo or while the host is alone; clients and multi-player sessions get a "cannot enter" message. Mine transitions fixed in BF-11. Still open: dropped `WorldItem_Network` and placed Bed/Chest/CraftingTable (`Spawn(true)`) are still destroyed on leaving Main (S5-T2). `Player_Network` is no longer `DontDestroyOnLoad` (S1-T6) while `AreaSwitch`, `MineEntrance` and `MineSystem` still call `SceneManager.LoadScene` → the player `NetworkObject` is likely destroyed when entering a house/store/mine, and after returning, the reloaded `Main.unity` in-scene `NetworkObject`s (`WorldNetworkBridges`, `NetworkPlayerRegistry`) are likely not spawned. Test: Play Solo → enter the store → exit → till soil.
- [DONE] **BF-11 (Owner: KienVu, BF-7 leftover):** After BF-4, entering the mine deletes the player: `MineEntrance.EnterMine` (line 97) and `MineSystem.ExitMineToFarm` (line 318) still call `SceneManager.LoadScene`, which destroys the network avatar and leaves the reloaded `Main.unity` in-scene `NetworkObject`s unspawned. Also, a client that joins while the host is inside the house/mine gets no avatar (`NetworkPlayerRegistry` only exists in `Main.unity`) and traps the host there (scene changes need the host alone). **Fix (code done 2026-12-12, compile-checked, awaiting Play Solo re-test):** both mine transitions load through `NetworkSceneTransition` (the entrance checks before opening the mine menu and before saving; the exit checks before clearing the floor, so a blocked exit keeps the player on the current floor), and `NetworkSessionService.HandleConnectionApproval` rejects joining clients while `NetworkPlayerRegistry` is not spawned (host inside the house/store/mine). Test: Play Solo → enter the mine → break a rock → leave by the return door → till soil; repeat with a knockout.
- [DONE] **BF-13 (Owner: KienVu, S5-T1 scope):** In co-op (a client, or a Relay / LOCAL host) nobody can enter the house, the stores or the mine: the BF-7 interim rule in `NetworkSceneTransition.CanLoadScene` blocks every scene change, because an NGO `Single` scene load would move every player into the same scene. KienVu wants per-player areas (4 players: one enters the house, only their view changes; the other 3 keep playing where they are). (A first version was written on 2026-12-12 but never reached any branch; this is the re-implementation on top of the current `kien` = `tuananh/main-before-clean`.) **Fix (code done 2026-12-17, compile-checked with `dotnet build`, awaiting MPPM Play Mode test):** new `LocalAreaTransition` — in co-op each machine loads the area scene for its own player only, additively, shifted by `buildIndex * 2000` on X; `Main.unity` stays loaded and active, so avatars, time, crops and the other players keep running. While inside, the farm camera, global lights, minimap and duplicate area HUD / EventSystem are switched off, the avatar is teleported (`NetworkTransform.Teleport`) to the paired door `StartPoint`, and on exit it returns to the door / mine entrance on the farm and the area scene is unloaded. Houses / stores share one layout per scene (two players in the same house see each other); mine floors are built per machine (local rocks and drops, remote avatars in the mine region hidden). Late joiners never load the host's area scene (`VerifySceneBeforeLoading`), and a disconnect inside an area restores the farm view. Play Solo is unchanged (BF-7 single-mode path). Known limits: the mine is per machine (players in the mine do not see each other); a shop canvas inside a store may show its own money text next to the Main HUD. Test (MPPM, Host + 1 Client): Client enters the house → only the Client's view changes, the Host keeps farming; Host enters the store → both inside different areas; Client leaves → back at the house door on the farm; both enter the same store → they see each other; Client enters the mine, breaks a rock, picks up the drop, leaves by the return door and by a knockout; then repeat once in Play Solo.

### Minor
- [DONE] **BF-14 (Owner: Codex, approved execution):** Session readiness, authoritative clock and sleep, and allowlisted gameplay input callsites are implemented. Local Unity C# compilation passed. Play Mode and MPPM are pending. The central Tab/Escape gameplay shortcut in Assets/UIManager/UIManager.cs requires separate scope approval.
- [DONE] **BF-15 (Owner: Codex, approved execution):** The shared gameplay gate reserves input for active, focused text fields through focus loss. The DataBook fallback keeps Escape-to-unfocus behavior. Local Unity C# compilation and an isolated gate harness passed. Play Mode and MPPM are pending. Central DataBook Escape dispatch in Assets/UIManager/UIManager.cs requires separate scope approval.
- [TODO] **BF-8 (Owner: TBD, multiplayer scope):** `private void OnDestroy()` hides `NetworkBehaviour.OnDestroy()` (CS0114) in `TimeManagerNetworkBridge` (line 114), `ShopNetworkBridge` (line 94) and `PlaceableNetworkBridge` (line 130) → NGO base cleanup is skipped.
- [TODO] **BF-9 (Owner: TBD):** `CraftingScreen.ReturnItemsToPlayer` (line 253) uses `FindAnyObjectByType<PlayerMovement>(FindObjectsInactive.Include)` → overflow drops can spawn at the inactive legacy `Player` in `Main.unity` (or at a remote avatar) instead of the local player.
- [TODO] **BF-10 (Owner: TBD):** The inactive legacy `Player` prefab instance is still in `Main.unity`; remove it once nothing depends on it.

### Already Planned (Not Counted as Bugs)
- `RanchManager` and `FishingMinigame` are local-only (S4-T4, S4-T5); only the Host loads `save.json` in multiplayer (S5-T2).

## FILE MODIFICATION LOG (FOR THESIS & CODE REVIEW)
| Sprint/Task | File Path | Status | Modified Methods & Line Ranges | Technical Summary |
|-------------|-----------|--------|-------------------------------|-------------------|
| RECIPE-1c | `Assets/Tests/RecipePlayMode.meta` | NEW | Folder GUID (1-3) | Register the test folder asset. |
| RECIPE-1c | `Assets/Tests/RecipePlayMode/RecipeProgressionTests.cs.meta` | NEW | Asset GUID (1-2) | Register the test script asset. |
| RECIPE-1c | `Assets/Tests/RecipePlayMode/Game.Recipes.Tests.PlayMode.asmdef.meta` | NEW | Asset GUID (1-2) | Register the test assembly asset. |
| RECIPE-1c | `Assets/Tests/RecipePlayMode/Game.Recipes.Tests.PlayMode.asmdef` | NEW | Assembly configuration (1-14) | Register the focused Play Mode test assembly. |
| RECIPE-1c | `Assets/Tests/RecipePlayMode/RecipeProgressionTests.cs` | NEW | `SetUp` (26-40), `TearDown` (43-51), `DiscoveryBatchesAlternativeIngredientsAndQueuesTheNextUnlock` (54-93), `SelectedScrollIsConsumedOnceAndKnownScrollStaysInItsSlot` (96-127) | Exercise recipe discovery and selected scroll consumption with the notification prefab used in Main. |
| RECIPE-1b1 | `Assets/Scripts/Crafting/PlayerRecipeManager.cs` | MODIFIED | `InitializeDefaultRecipes` (82-94), `CheckForAutoUnlocks` (107-160), `UnlockRecipe` (162-182) | Notify once when ingredient discovery adds a recipe. Preserve silent default initialization and the ingredient group rule. |
| RECIPE-1b2 | `Assets/Scripts/Networking/Player/InventoryNetworkBridge.cs` | MODIFIED | `IsLocalInventoryBound` (90), `TryBindLocalSystems` (126-177), `OnSlotsChanged` (201-243), `CreditWorldPickup` (585-599), `CreditWorldPickupClientRpc` (602-605), `DiscoverReceivedItem` (607-614) | Deliver accepted pickup credit to the host owner directly or to the remote owner by targeted RPC. Keep inventory snapshots silent and avoid echoing slot replication back. |
| RECIPE-1b3 | `Assets/Scripts/Networking/World/WorldItemNetworkBehaviour.cs` | MODIFIED | `CanPickupLocally` (93-107), `RequestPickupServerRpc` (113-175) | Wait for the local inventory bind and credit the accepted pickup before despawning the drop. |
| RECIPE-1b4 | `Assets/Scripts/Crafting/RecipeScrollUsage.cs` | MODIFIED | `Awake` (13-16), `TryUseScroll` (33-74) | Use the owner-bound selected slot, remove one scroll before unlocking, and keep known scrolls. |
| RECIPE-1b5 | `Assets/Scripts/Crafting/RecipeUnlockPopupUI.cs` | MODIFIED | `OnEnable` (29-36), `Start` (38-41), `SubscribeToLocalRecipes` (43-49), `OnDisable` (51-63), `HandleUnlockNotification` (65-74), `DisplayPendingBatches` (76-83), `GatherAndDisplayBatch` (85-170) | Maintain one subscription and drain queued unlocks after the visible batch fades. |
| AUDIO-BGM-1a | `Assets/Scripts/Audio/SFXManager.cs` | MODIFIED | Music source and settings (21-23, 89); `Awake` (144-153); `OnDestroy` (160); `HandleMusicSessionModeChanged` and `StopBackgroundMusic` (174-205) | Play one dedicated local source after session readiness and stop on Offline. |
| AUDIO-BGM-1b | `Assets/Scripts/Audio/BackgroundMusicSettings.cs` | NEW | Resource path and clip, volume, and loop settings (3-20) | Expose music settings in the Inspector. |
| AUDIO-BGM-1c | `Assets/Scripts/Audio/BackgroundMusicSettings.cs.meta` | NEW | Script GUID (1-2) | Assign a unique Unity script GUID for the settings asset reference. |
| AUDIO-BGM-1d | `Assets/Resources/Audio/BackgroundMusicSettings.asset` | NEW | Script and clip references, volume, and loop (12-17) | Reference the supplied imported AudioClip with volume 0.35 and looping enabled. |
| AUDIO-BGM-1e | `Assets/Resources/Audio/BackgroundMusicSettings.asset.meta` | NEW | Asset GUID and native asset importer (1-8) | Preserve the settings asset identity and main object file ID. |
| S1-T1 | `Packages/manifest.json` | MODIFIED | Dependencies block (lines 2-55) | Added NGO 2.0.0, Multiplayer Services 2.1.0, MPPM 1.2.0 |
| S1-T2 | `Assets/Scripts/Networking/Core/NetworkSessionService.cs` | NEW then MODIFIED | Full file (1-280); Events block (lines 36-46); RelayServerData fix (lines 198, 241) | Session manager for Solo/Relay Host/Relay Client; 60Hz tick; Application.runInBackground; Fixed CS0592: removed [Header] from events, replaced with XML comments; Fixed CS0234/CS0266: RelayServerData → AllocationUtils.ToRelayServerData; Fixed CS0266: TickRate cast to uint |
| S1-T3 | `Assets/Scripts/Networking/Core/NetworkPlayerRegistry.cs` | NEW then MODIFIED | Full file (1-180); Added `using System;` (line 1) | Server-authoritative clientId->slot mapping (0-3); spawn management; Fixed CS0246: added missing `using System;` for Action<> |
| S1-T4 | `Assets/Scripts/Networking/UI/NetworkBootstrapUI.cs` | NEW then MODIFIED | Full file (1-403); SubscribeEvents/UnsubscribeEvents (lines 104-121) | Initial: procedural UI generation; Refactored: Inspector-only SerializeField UI references (Rule D); Fixed CS0176: static event access via type name |
| S1-T5 | `Assets/Scripts/Networking/Player/PlayerNetworkAvatar.cs` | NEW then MODIFIED | Full file (1-280); ConfigureNetworkTransform (lines 107-124); SetComponentEnabled signature (line 166); GetLocalPlayerInventory (lines 306-314) | Owner/Remote component toggling; facing direction NetworkVariable; legacy bridges; Fixed CS0246: removed Sprint 2 InventoryNetworkBehaviour reference; Fixed CS0103/CS0246: removed runtime NetworkTransformSettings config (configure via Inspector); Fixed CS1503: SetComponentEnabled takes Behaviour not MonoBehaviour |
| S1-T6 | `Assets/Scripts/PlayerMovement.cs` | MODIFIED | Full rewrite (1-346); added legacy `instance` property (line 52) | Removed DontDestroyOnLoad singleton; input gated by IsOwner; legacy Instance bridge preserved; Fixed CS0117: added `public static PlayerMovement instance => Instance;` |
| S1-T7a | `Assets/Scripts/PlayerStamina.cs` | MODIFIED | Full rewrite (1-187); added legacy `Max`/`Current` properties (lines 41-43) | NetworkVariable sync; Owner-authoritative consumption with ServerRpc validation; legacy events preserved; Fixed CS1061: added `Max` and `Current` property aliases |
| S1-T7b | `Assets/Scripts/ShopNMoney/PlayerMoney.cs` | MODIFIED | Full rewrite (1-132); NetworkVariable<int> CurrentMoney; ServerRpc Add/TrySpend/Load | NetworkVariable sync; Owner-authoritative spend with ServerRpc validation; legacy events preserved; Fixed CS0102: removed duplicate OnMoneyChanged event |
| S1-T8a | `Assets/Scripts/CameraFollow.cs` | MODIFIED | Full rewrite (1-54); removed PlayerMovement.Instance dependency; added Initialize(Transform) | Per-player camera; no singleton coupling; clamping maintained |
| S1-T8b | `Assets/Scripts/InteractController.cs` | MODIFIED | Full rewrite (1-46); fixed null Camera fallback in Awake | Per-player interaction raycast; robust camera resolution |
| S1-T8c | `Assets/Scripts/UI/Minimap/MinimapUI.cs` | MODIFIED | Fixed typo line 95; uses PlayerNetworkAvatar.LocalInstance | Tracks local player via NetworkAvatar; supports multi-player icon registry |
| S1-T9 | `Assets/Scripts/Networking/Player/PlayerNetworkAvatar.cs` (inspector setup) | MODIFIED | N/A - prefab wiring | NetworkManager.PlayerPrefab = Player_Network.prefab variant with NetworkObject, NetworkTransform, PlayerNetworkAvatar |
| POST-S1 FIX | `Assets/Scripts/SaveManager.cs` | MODIFIED | Line 1 | Removed `using NUnit.Framework;` |
| POST-S1 FIX | `Assets/Scripts/Crop/CropData.cs` | MODIFIED | Line 1 | Removed `using NUnit.Framework;` |
| POST-S1 FIX | `Assets/Scripts/InventoryData.cs` | MODIFIED | Line 1 | Removed `using NUnit.Framework;` |
| POST-S1 FIX | `Assets/Scripts/Networking/Core/NetworkSessionService.cs` | MODIFIED | Line 10-11; lines 198, 241; line 92 | Removed duplicate `using Unity.Services.Relay;`; Fixed RelayServerData API; Fixed TickRate cast |
| POST-S1 FIX | `Assets/Scripts/Networking/UI/NetworkBootstrapUI.cs` | MODIFIED | Lines 104-121 | Fixed CS0176: static event access via type name |
| POST-S1 FIX | `Assets/Scripts/Networking/Player/PlayerNetworkAvatar.cs` | MODIFIED | Lines 107-124; line 166; lines 306-314 | Fixed CS0246/CS0103/CS1503/CS0246; removed runtime NetworkTransform config; SetComponentEnabled takes Behaviour |
| POST-S1 FIX | `Assets/Scripts/ShopNMoney/ShopScreen.cs` | MODIFIED | Lines 122-136; lines 213-216 | Fixed CS0176: static event access via type name |
| POST-S1 FIX | `Assets/Scripts/ShopNMoney/MoneyUI.cs` | MODIFIED | Lines 9-22 | Fixed CS0176: static event access via type name |
| POST-S1 FIX | `Assets/Scripts/PlayerMovement.cs` | MODIFIED | Line 52 | Fixed CS0117: added `public static PlayerMovement instance => Instance;` |
| POST-S1 FIX | `Assets/Scripts/PlayerStamina.cs` | MODIFIED | Lines 41-43 | Fixed CS1061: added `Max` and `Current` property aliases |
| POST-S1 FIX | `Assets/Scripts/Drops/ItemCollector.cs` | MODIFIED | Lines 1-3, 40-54, 105-110, 140-144 | Added `[MP-HOOK]` `CanCollectLocally()` (`IsOwner` + offline singleplayer fallback) to `Update()`, `Collect()`, and `OnTriggerEnter2D()` |
| POST-S1 FIX | `Assets/Scripts/ShopNMoney/PlayerMoney.cs` | MODIFIED | Lines 30-39, 51-57, 71-76 | Guarded `Instance` fallback & `OnMoneyChangedInternal` with `IsOwner`; emit initial balance in `OnNetworkSpawn()` |
| POST-S1 FIX | `Assets/Scripts/ShopNMoney/MoneyUI.cs` | MODIFIED | Lines 1-82 | Added throttled (`0.25s`) lazy rebind to active local `PlayerMoney` (ignoring inactive legacy `Player` and remote avatars) |
| POST-S1 FIX | `Assets/Scripts/ShopNMoney/ShopManager.cs` | MODIFIED | Lines 49-58 | Updated `ResolveDependencies()` to rebind `playerMoney` if pointing to inactive legacy `Player` or remote avatar |
| SESSION FIX | `Assets/Scripts/Networking/Core/NetworkSessionService.cs` | MODIFIED | `StartHostAsync`/`StartClientAsync`/`JoinAsync` (183-285); `GetInitializationOptions`/`EnsureSignedInAsync`/`FallbackToLocalHostAsync` (287-350) | Repaired malformed join flow; added Editor process profile, cached concurrent sign-in with retry reset, classified Relay fallback, LOCAL client join, and `JoinAsync` delegation |
| SESSION FIX | `Assets/Scripts/Networking/UI/NetworkBootstrapUI.cs` | MODIFIED | `ShowHostJoinCode`/`SetSessionButtonsInteractable` (168-225); async handlers (270-391); `OnSessionModeChanged` (397-425) | Replaced fire-and-forget session handlers with main-context `async void` plus `try/finally` button locking, accepts LOCAL join code and displays local endpoint; no `ContinueWith` |
| SESSION FIX | `Assets/Scripts/FarmInputController.cs` | MODIFIED | `Update`/`ResolveDependencies`/`CanProcessLocalInput` (82-173); public tool actions and animation callbacks (304-702) | Removed malformed unreachable block; networked resolution is LocalInstance-only with no scene search, and Update/tool entry points require a spawned owner NetworkObject |
| HF-1 | `Assets/Scripts/Networking/Player/PlayerNetworkAvatar.cs` | MODIFIED | `OnNetworkSpawn` (lines 77-130) | Guards owner-only facing write; activates the visual renderer and binds the owner camera to the local avatar |
| HF-2 | `Assets/Scripts/Networking/Core/NetworkPlayerRegistry.cs` | MODIFIED | `SpawnPlayerAvatar` (lines 113-153) | Handles null/empty spawn point arrays and forces spawn positions onto z = 0 |
| HF-3 | `Assets/Scripts/PlayerMovement.cs` | MODIFIED | `OnNetworkSpawn` (lines 55-80) | Normalizes the local owner's transform to z = 0 before owner movement initializes |
| HF-4 | `Assets/Scripts/CameraFollow.cs` | MODIFIED | `LateUpdate` (lines 38-66) | Rebinds null/inactive targets to the active local network avatar, retaining active legacy PlayerMovement fallback |
| HF-5 | `Assets/Scripts/Crafting/CraftingSystem.cs` | MODIFIED | `ResolvePlayerInventory`/`BindCraftingUI` (lines 37-81); `IsShapeMatching`/`GetGridBounds`/`ExecuteCrafting` (lines 139-290) | Prefers active local avatar inventory, falls back to active scene inventory, and rejects null/invalid recipe-grid references before inventory side effects |
| HF-6 | `Assets/Scripts/Networking/Core/NetworkPlayerRegistry.cs` | MODIFIED | `OnNetworkSpawn`/`OnNetworkDespawn` (lines 32-88); `HandleClientConnected`/`AssignSlot` (lines 90-141); `SpawnPlayerAvatar`/`RegisterPlayerAvatar` (lines 155-228) | Resets per-session registry state, subscribes to server-wide connects, backfills the host first then other clients, reuses slots, adopts existing player objects, and spawns/assigns only when needed |
| S3-T1a | `Assets/Scripts/Networking/World/SoilManagerNetworkBridge.cs` | NEW | Full file (lines 1-342) | `NetworkSoilTileData` + `NetworkList` replication & `ServerRpc` handlers for till, water, plant, harvest, fertilizer, clear crop/soil, and late-join hydration |
| S3-T1b | `Assets/Scripts/SoilManager.cs` | MODIFIED | `HandleNewDay` (lines 192-278); `SpawnAndPlantCrop` & `ApplyNetworkTileState` (lines 415-509) | Server-authoritative `HandleNewDay` + daily `NetworkList` sync; server crop spawn helper and client tile/crop state application |
| S3-T1c | `Assets/Scripts/FarmInputController.cs` | MODIFIED | `OnCompleteSickle` (394-404); `Seed` (476-508); `TryHarvestAtMouse` (569-578); `Fertilizer` (639-646); `OnWaterAnimationComplete`/`OnHoeAnimationComplete`/`OnShovelAnimationComplete` (688-735); helpers (748-770) | Minimal `[MP-HOOK]` routing for all farming tools and `Axe`/`Pickaxe` to server bridges while preserving Play Solo |
| S3-T2a | `Assets/Scripts/Drops/ItemDropSpawner.cs` | MODIFIED | `ResolvePrefab` (33-53); `SpawnDrop`/`TrySpawnNetworked` (69-128) | Prefers `WorldItem_Network` prefab; blocks client-side local drop spawning; normalizes `z = 0f` and passes `landingPos` before `NetworkObject.Spawn(true)` |
| S3-T2b | `Assets/Scripts/Networking/World/WorldItemNetworkBehaviour.cs` | MODIFIED | `_landingPosition`/`_hasLandingPosition` (22-26); `RequestPickupServerRpc` (146-152); `DespawnOnServer` (175-189); `ApplyNetworkDataToLocal`/`InitializeServerData` (206-232) | Fixed pre-spawn `IsServer` guard in `InitializeServerData`, fixed client-side `NetworkObject.Despawn` bug, and replicated toss `landingPos` |
| S3-T2c | `Assets/Scripts/Drops/WorldItem.cs` | MODIFIED | `TryMergeWithNearby` (232-238) | Skips local ground merge when `WorldItemNetworkBehaviour.IsSpawned` to prevent client `Destroy` on networked pickups |
| S3-T3a | `Assets/Scripts/Networking/World/WorldResourceNetworkBridge.cs` | NEW | Full file (lines 1-294) | `NetworkTreeNodeData` & `NetworkRockNodeData` `NetworkList` + `ServerRpc`/`ClientRpc` sync for shared Tree & Rock destruction and late-join hydration |
| S3-T3b | `Assets/Scripts/Tree.cs` & `Assets/Scripts/Rock.cs` | MODIFIED | `Tree.Hit`/`PlayHitFeedback` (39-70); `Rock.Hit` (24-28) | Server-only damage/drop guard + shared `PlayHitFeedback()` for client tree shake & leaf particles |
| HF-7 | `FarmInputController.cs`, `SoilManagerNetworkBridge.cs`, `WorldResourceNetworkBridge.cs` | MODIFIED | `TryUseNetworkSoilBridge`/`TryUseNetworkResourceBridge` (748-785); `Request*` guards & `OnListChanged` (`Full`/`Remove`/`RemoveAt`) | Prevented silent local-only fallback when bridges are missing/unspawned in `Main.unity`; added explicit `Debug.LogWarning` diagnostics and `EventType.Full`/`Remove`/`RemoveAt` replication handling |
| HF-8 | `NetworkPlayerRegistry.cs`, `NetworkBootstrapUI.cs` | MODIFIED | `NetworkPlayerRegistry` (`_activePlayerCount`, `OnPlayerCountChanged`, `UpdateServerPlayerCount`); `NetworkBootstrapUI` (`UpdatePlayerCountHud`, `OnPlayerCountChanged`) | Replicated authoritative player count (`Players: X/4`) to Host and all remote Clients on join/leave, preserving `Players: 1/4` in Play Solo |
| HF-9 | `Assets/Scripts/Networking/UI/NetworkBootstrapUI.cs` | MODIFIED | `ShowClientSessionHud` (lines 197-215); `OnLocalClientConnected` (lines 466-486) | Activated `joinCodeDisplayPanel` on remote Clients upon connection for both Relay Join Code (`JOIN CODE: ...`, Copy button visible) and Local IP (`LOCAL (127.0.0.1:7777)`), fixing missing top-left HUD on `Client-1` |
| S4-W1a | `Assets/Scripts/Networking/World/PlaceableStructure.cs` | NEW | Full file (lines 1-147) | `PlaceableStructureType` enum & `IInteractable` component routing Chest, CraftingTable, and Bed Sleep Vote |
| S4-W1b | `Assets/Scripts/Networking/World/PlaceableNetworkBridge.cs` | NEW | Full file (lines 1-391) | `NetworkPlacedStructureData` `NetworkList` + `ServerRpc` placement/Pickaxe removal on unified `FarmInputController`/`SoilManager` grid |
| S4-W1c | `Assets/Scripts/Items/ItemData.cs`, `InventoryNetworkBridge.cs`, `SoilManager.cs`, `SoilManagerNetworkBridge.cs`, `FarmInputController.cs`, `InteractController.cs` | MODIFIED | `ItemData` (44-87); `InventoryNetworkBridge.TryConsumeItemServer` (583-618); `SoilManager.Tilled` (75-79); `SoilManagerNetworkBridge.TillServerRpc` (240-244); `FarmInputController` (40, 105-114, 443-457, 707-717, 755-815); `InteractController` (1-72) | Added `PlaceableStructureType` on `ItemData`, server item consumption, mutual soil/structure overlap guards, Right-Click placement, Pickaxe removal, and `E`/Right-Click interaction routing |
| S4-T1 | `Assets/Scripts/Networking/World/TimeManagerNetworkBridge.cs`, `TimeManager.cs`, `Bed.cs` | NEW + MODIFIED | `TimeManagerNetworkBridge` (1-225); `TimeManager` (114-127, 265-285); `Bed` (48-77) | Server-authoritative clock/day/season sync, `ReadyCount/ActivePlayerCount` Sleep Vote with disconnect re-evaluation, and 02:00 AM auto-pass-out |
| S4-T2 | `Assets/Scripts/Networking/World/ShopNetworkBridge.cs`, `ShopNPC.cs` | NEW + MODIFIED | `ShopNetworkBridge` (1-151); `ShopNPC` (48-85, 195-204, 250-272, 495-525) | `NetworkShopRotationData` `NetworkList` replicating `ShopNPC` daily seed/season rotation to all Clients and owner-gated NPC trigger |
| S4-HF1 | `ShopManager.cs`, `ShopNPC.cs`, `PlaceableNetworkBridge.cs`, `FarmInputController.cs`, `ShippingBin.cs` | MODIFIED | `ShopManager` (49-65, 275-296); `ShopNPC` (350-375); `PlaceableNetworkBridge` (272-304, 470-485); `FarmInputController` (855-875); `ShippingBin` (19-33, 60-68, 108-150) | Fixed Client shop purchase replication via `InventoryNetworkBridge`, added `PlaceableNetworkBridge` placement diagnostics & active `Tilemap` resolution, and restored `ShippingBin` `P`-key quick sale bridge lookup |
| S4-HF2 | `Assets/Scripts/Networking/Player/InventoryNetworkBridge.cs` | MODIFIED | `TryAddItemLocally` (lines 629-635) | Removed the explicit `RequestAddItemServerRpc` after local mutation because `OnLocalInventoryChanged` already pushes the full inventory, preventing shop purchases from granting two items |
| BF-7a | `Assets/Scripts/Networking/Core/NetworkSceneTransition.cs` | NEW | Full file (lines 1-77): `CanLoadScene`, `LoadScene` | Static scene-change entry point: offline → `SceneManager.LoadScene`; server alone → `NetworkSceneManager.LoadScene(Single)`; clients / multi-player sessions blocked until S5-T1 |
| BF-7b | `Assets/Scripts/AreaSwitch.cs` | MODIFIED | `OnTriggerEnter2D` (lines 36-46, 60-61) | `[MP-HOOK]` local-avatar check (BF-6 door part), blocked-session message before saving, load via `NetworkSceneTransition.LoadScene` |
| BF-7c | `Assets/Scripts/Networking/Core/NetworkPlayerRegistry.cs` | MODIFIED | `SpawnPlayerAvatar` (lines 239-241) | `SpawnAsPlayerObject(clientId, false)` so NGO moves the avatar to DontDestroyOnLoad during single-mode scene loads instead of destroying it |
| BF-7d | `Assets/Scripts/Networking/UI/NetworkBootstrapUI.cs` | MODIFIED | `Awake` (lines 58-67); new `AdoptSceneUI` (lines 80-134) | The duplicate UI in a reloaded `Main.unity` hands its scene UI references to the persistent instance, which rebinds buttons and restores the Solo/Host/Client HUD (or the main menu when offline) |
| BF-1a | `Assets/Scripts/UI/Minimap/MinimapUI.cs` | MODIFIED | `playerIcon` field (lines 14-16); `LateUpdate` (lines 73-74) | `[MP-HOOK]` restored the `playerIcon` field removed in S1-T8c; `LateUpdate` moves `playerIcon` instead of `mapView` |
| BF-1b | `Assets/Scenes/Main.unity` | MODIFIED | `MinimapUI` components (lines 7212, 478676) | Re-linked `playerIcon`: world map → `WorldMapPlayerIcon` (RectTransform 1292177833), corner minimap → `PlayerIcon` (RectTransform 1998075428) |
| BF-4 | `ProjectSettings/EditorBuildSettings.asset` | MODIFIED (by KienVu) | `m_Scenes` list (lines 20-22) | Added `Assets/Scenes/Mine.unity` to Build Settings so the mine scene can be loaded |
| BF-11a | `Assets/Scripts/Mining/Interactables/MineEntrance.cs` | MODIFIED | `Interact` (lines 62-63); `EnterMine` (lines 85-86, 101-105); new `IsSceneChangeBlocked` (lines 108-117) | `[MP-HOOK]` blocked-session warning before opening the mine menu and before saving; load the mine via `NetworkSceneTransition.LoadScene` and re-enable the entrance if the load did not start |
| BF-11b | `Assets/Scripts/Mining/Core/MineSystem.cs` | MODIFIED | `ExitMineToFarm` (lines 289-295, 325-326) | `[MP-HOOK]` check `NetworkSceneTransition.CanLoadScene` before clearing the floor (toast + stay on the floor when blocked); return to the farm via `NetworkSceneTransition.LoadScene` (also used by the knockout return) |
| BF-11c | `Assets/Scripts/Networking/Core/NetworkSessionService.cs` | MODIFIED | `HandleConnectionApproval` (lines 134-143) | Reject joining clients while `NetworkPlayerRegistry` is not spawned (host inside the house/store/mine), so no client is left without an avatar and the host is never trapped outside `Main.unity` |
| BF-12a | `Assets/Scripts/Networking/World/TimeManagerNetworkBridge.cs` | MODIFIED | `_sleepFadeOutSeconds` (lines 23-25); `OnSleepStarted`/`OnSleepCompleted` (lines 48-57); `OnNetworkDespawn` (lines 127-131); `Update` (line 164); new `CancelSleepVote` (lines 193-201) + `CancelSleepVoteServerRpc` (lines 216-230); `SubmitSleepVoteServerRpc` (line 205); `EvaluateSleepVoteOnServer` (lines 250-252); new `SleepAfterFadeOutRoutine` + `BeginSleepClientRpc` (lines 256-271); `NotifySleepCompletedClientRpc` (lines 307-308) | Vote cancel; when every player is ready the server tells all clients to fade out, waits 2.5 s, then advances the day; clients get `OnSleepCompleted` after the morning (vote or 02:00 AM pass-out); votes/cancels ignored while the fade is pending |
| BF-12b | `Assets/Scripts/Bed.cs` | MODIFIED | `State`/fields (lines 26-35); new `OnEnable`/`OnDisable` (lines 48-71); `Update` (lines 74-96); `SetAsking` (line 123); new `GetSpawnedTimeBridge`, `JoinSleepVote`, `LeaveSleepVote`, `ShowWaitingText`, `HandleSleepVoteChanged`, `HandleNetworkSleepStarted`, `HandleNetworkSleepCompleted`, `NetworkWakeUpRoutine` (lines 126-197); `SleepRoutine` tail → new `WakeUpRoutine` (lines 210-228); `BuildUI` (lines 262-264) | `[MP-HOOK]` Sleep Vote flow: Y = lie in bed + vote with "ready/required" text, N = get up; synchronized fade-out / wake-up driven by the bridge events; releases the player if the bed is removed; offline/house sequence unchanged (shared `WakeUpRoutine`) |
| BF-12c | `Assets/Scripts/Networking/World/PlaceableStructure.cs` | MODIFIED | `CanInteract` (lines 58-59) | `[MP-HOOK]` beds that carry a `Bed` sleep zone are not E / right-click interactables (no more instant sleep without prompt) |
| BF-12d | `Assets/Prefabs/Item/Bed_Network.prefab` | MODIFIED | Root `Transform.m_Children`; new child `WakeupPoint` (GameObject 5918273645091827301, Transform …302 at local (0, -1.5), BoxCollider2D …303 trigger 1x1, `Bed` …304 with `wakeUpPoint` = itself) | Same setup as the house bed `WakeupPoint` in `indoor.unity`: walk to the foot of the placed bed to get the sleep prompt; wake up there |
| BF-13a | `Assets/Scripts/Networking/Core/LocalAreaTransition.cs` | NEW | Whole file (lines 1-471): `ShouldUseLocalAreas`, `IsFarmScene`, `EnterArea`, `ExitToFarm`, `GetAreaOffset`, `IsLocalAreaObject`, `GetLocalAreaSceneAt`, `IsInstancedAreaPosition`, `ResolveFarmPosition`; private `HandleSceneLoaded`, `SwitchToAreaPresentation`, `HideAreaDuplicates<T>`, `HideFarmGlobalLights`, `RestoreFarm`, `FindAreaStartPosition`, `TeleportLocalPlayer`, session-end handlers, `VerifySceneBeforeLoading` | Co-op per-player areas: additive local load of the house / store / mine scene shifted by `buildIndex * 2000` on X, `Main.unity` stays loaded; swaps the farm camera, global `Light2D`s, minimap and duplicate area HUD/EventSystem for the area ones; teleports the avatar with `NetworkTransform.Teleport` to the paired door `StartPoint` and back to the recorded farm position; stops `MapNavigator`; cleans up on disconnect / Offline; NGO scene sync rejects additive area scenes for late joiners |
| BF-13b | `Assets/Scripts/Networking/Core/NetworkSceneTransition.cs` | MODIFIED | Class summary (lines 6-13); `CanLoadScene` (lines 29-34, 37, 43); `LoadScene` new optional `farmReturnPosition` (lines 57-61) + co-op branch (lines 76-87) | Co-op sessions are no longer blocked: a farm-scene target calls `LocalAreaTransition.ExitToFarm`, any other scene calls `LocalAreaTransition.EnterArea`; Play Solo keeps the BF-7 `NetworkSceneManager` single-mode load |
| BF-13c | `Assets/Scripts/AreaSwitch.cs` | MODIFIED | New `TransitionScene` / `StartPoint` getters (lines 16-18); `OnTriggerEnter2D` (lines 43, 64-66) | `[MP-HOOK]` exposes the door pair and start point to `LocalAreaTransition`; passes this door's `startPoint` as the co-op farm return position |
| BF-13d | `Assets/Scripts/Mining/Interactables/MineEntrance.cs` | MODIFIED | `EnterMine` (lines 85, 101-108); new `GetReturnSpawnPosition` (lines 111-114); comment (line 116) | `[MP-HOOK]` co-op returns the player in front of this entrance and re-enables the entrance (Main.unity is not reloaded) |
| BF-13e | `Assets/Scripts/Mining/Core/MineSystem.cs` | MODIFIED | `ExitMineToFarm` (lines 325-338); `ClearLeftoverWorldItems` (lines 622, 627-628, now non-static) | `[MP-HOOK]` after a co-op exit / knockout clear `MineTransitionContext` return flags, face down and `ResetMovementLocks` (no Main reload does it); floor cleanup only destroys drops of the mine scene, never farm drops |
| BF-13f | `Assets/Scripts/Mining/Map/MineMapGenerator.cs` | MODIFIED | `GenerateFloor` (lines 67-69) | `[MP-HOOK]` floor prefab instantiated at `LocalAreaTransition.GetAreaOffset(gameObject.scene)` (zero in Play Solo) |
| BF-13g | `Assets/Scripts/Rock.cs` | MODIFIED | `Hit` (lines 80-82) | `[MP-HOOK]` clients may break rocks that belong to their own local area scene (mine); farm rocks stay server-authoritative |
| BF-13h | `Assets/Scripts/Drops/ItemDropSpawner.cs` | MODIFIED | `using UnityEngine.SceneManagement` (line 3); `SpawnDrop(..., CropQuality, ...)` (lines 77-82, 100-106) | `[MP-HOOK]` drops inside a local area are created on every machine as unspawned local `WorldItem`s moved into the area scene (unloaded with it); farm drops keep the server-only networked path |
| BF-13i | `Assets/Scripts/FarmInputController.cs` | MODIFIED | `Update` (lines 160-161) | `[MP-HOOK]` farm tools are ignored while the local player is inside a co-op area |
| BF-13j | `Assets/Scripts/InteractController.cs` | MODIFIED | `TryInteract` (lines 54-55) | `[MP-HOOK]` re-resolve `Camera.main` when the cached farm camera is switched off inside an area |
| BF-13k | `Assets/Scripts/Mining/Core/MineActionController.cs` | MODIFIED | `ResolveDependencies` (lines 223-228) | `[MP-HOOK]` use the visible (Main.unity) hotbar when the mine HUD copy is hidden in co-op |
| BF-13l | `Assets/Scripts/FarmStore.cs` | MODIFIED | New `IsLocalPlayer` (lines 42-46); `OnCollisionEnter2D` (line 50); `OnCollisionExit2D` (line 61) | `[MP-HOOK]` only the local player's avatar opens / closes this machine's shop UI (several players can share a store) |
| BF-13m | `Assets/Scripts/SaveManager.cs` | MODIFIED | `CaptureAndWrite` (lines 103-104) | `[MP-HOOK]` saving inside a co-op area stores the farm return position, not the shifted area position |
| BF-13n | `Assets/Scripts/Networking/Player/PlayerNetworkAvatar.cs` | MODIFIED | `using System.Collections.Generic` (line 2); `LateUpdate` (line 235); new `UpdateInstancedAreaVisibility` + fields (lines 239-278) | `[MP-HOOK]` remote avatars standing in the per-machine mine region are hidden and non-solid (each machine builds its own floors); restored when they leave |
| BF-14 | `Assets/Scripts/Networking/Core/NetworkSessionService.cs` | MODIFIED | Readiness and fields (58-71), ConfigureNetworkManager (116), connection callbacks (168-198), StartSoloAsync through ConfigureTransportAsync (200-311), ShutdownAsync through OnDestroy (363-434) | Confirms the local NGO connection, forces solo loopback, and reloads Main after active-session teardown to restore load values and discard old scene sleep routines. |
| BF-14 | `Assets/Scripts/TimeManager.cs` | MODIFIED | Update, GoToSleep, DebugSkipOneDay/DebugSkipThirtyDays (lines 4, 57, 107-108, 230-231, 234, 326, 331, 338) | Gates local clock and day mutations on active server authority. Removes the deferred sleep queue and preserves clock and lighting refresh. |
| BF-14 | `Assets/Scripts/Networking/UI/NetworkBootstrapUI.cs` | MODIFIED | Join state (44-45), AdoptSceneUI (109), OnConfirmJoinClicked and OnBackFromJoinInputClicked (425-484), OnSessionModeChanged (518-522) | Ties the lobby to local readiness and lets the existing Back button cancel a pending join. |
| BF-14 | `Assets/Scripts/Networking/World/TimeManagerNetworkBridge.cs` | MODIFIED | OnNetworkSpawn/OnNetworkDespawn, Update, RequestSleepVote, SubmitSleepVoteServerRpc, EvaluateSleepVoteOnServer, ExecuteServerSleepToMorning, clock sync callbacks (lines 99-100, 108, 162-163, 176, 199, 244-245, 269, 306-308, 310-312, 314-315) | Prevents sleep progression outside an active server session and defers the remote clock snapshot until local connection succeeds. |
| BF-14 | `Assets/Scripts/Networking/Core/GameplayInputGate.cs` | NEW | IsSessionActive, CanRead (lines 1-16) | Shared local session gate and Unity asset registration. |
| BF-14 | `Assets/Scripts/Networking/Core/GameplayInputGate.cs.meta` | NEW | Unity asset GUID (lines 1-2) | Shared local session gate and Unity asset registration. |
| BF-14 | `Assets/Scripts/InteractController.cs` | MODIFIED | Update (lines 26-28) | Routes the local gameplay input callsite through GameplayInputGate. |
| BF-14 | `Assets/Scripts/Hotbar/HotbarController.cs` | MODIFIED | Update (lines 118-119) | Routes the local gameplay input callsite through GameplayInputGate. |
| BF-14 | `Assets/Scripts/Inventory/Inventory.cs` | MODIFIED | Update (lines 120-121) | Routes the local gameplay input callsite through GameplayInputGate. |
| BF-14 | `Assets/Scripts/UI/Minimap/MinimapUI.cs` | MODIFIED | Update (lines 58-59) | Routes the local gameplay input callsite through GameplayInputGate. |
| BF-14 | `Assets/Scripts/WorldMapClick.cs` | MODIFIED | OnPointerClick (lines 50-51) | Routes the local gameplay input callsite through GameplayInputGate. |
| BF-14 | `Assets/Scripts/ShopNMoney/ShopNPC.cs` | MODIFIED | Update (lines 218-219) | Routes the local gameplay input callsite through GameplayInputGate. |
| BF-14 | `Assets/Scripts/ShopNMoney/ShippingBin.cs` | MODIFIED | Update (lines 127-128) | Routes the local gameplay input callsite through GameplayInputGate. |
| BF-14 | `Assets/Scripts/Ranch/RanchManager.cs` | MODIFIED | Update (lines 87-88) | Routes the local gameplay input callsite through GameplayInputGate. |
| BF-14 | `Assets/Scripts/SeasonMapManager.cs` | MODIFIED | Update (lines 50-51) | Routes the local gameplay input callsite through GameplayInputGate. |
| BF-14 | `Assets/Scripts/Bed.cs` | MODIFIED | Update (lines 74-76) | Routes the local gameplay input callsite through GameplayInputGate. |
| BF-14 | `Assets/Scripts/Npc.cs` | MODIFIED | Update (lines 20-21) | Routes the local gameplay input callsite through GameplayInputGate. |
| BF-14 | `Assets/Scripts/DialogueUI.cs` | MODIFIED | Update (lines 40-41) | Routes the local gameplay input callsite through GameplayInputGate. |
| BF-14 | `Assets/Scripts/Crafting/RecipeBookItemController.cs` | MODIFIED | Update (lines 34-36) | Routes the local gameplay input callsite through GameplayInputGate. |
| BF-14 | `Assets/Scripts/Crafting/RecipeScrollUsage.cs` | MODIFIED | Update (lines 18-20) | Routes the local gameplay input callsite through GameplayInputGate. |
| BF-14 | `Assets/Scripts/FarmStore.cs` | MODIFIED | Update (lines 25-26) | Routes the local gameplay input callsite through GameplayInputGate. |
| BF-14 | `Assets/Scripts/Mining/Core/MineActionController.cs` | MODIFIED | Update (lines 44-45) | Routes the local gameplay input callsite through GameplayInputGate. |
| BF-14 | `Assets/Scripts/InventoryTester.cs` | MODIFIED | Update (lines 134-136) | Routes the local gameplay input callsite through GameplayInputGate. |
| BF-14 | `Assets/Scripts/Fishing/FishingQuickTester.cs` | MODIFIED | Update (lines 67-68) | Routes the local gameplay input callsite through GameplayInputGate. |
| BF-14 | `Assets/Scripts/Mining/Debug/MineBackdoorExitTester.cs` | MODIFIED | Update (lines 152-153) | Routes the local gameplay input callsite through GameplayInputGate. |
| BF-14 | `Assets/Scripts/PlayerMovement.cs` | MODIFIED | Update, FixedUpdate (lines 323-324, 500-502) | Zeroes owner movement input while blocked and preserves physics-driven knockback. |
| BF-14 | `Assets/Scripts/FarmInputController.cs` | MODIFIED | Update, ClearInputHighlight, CanProcessLocalInput, Use, Seed, Water, Harvest, Axe, Pickaxe (lines 148-154, 174-176, 194-196, 210-216, 303-305, 470-471, 837-838, 914-915, 949-950, 1091-1092, 1166-1167) | Gates tool and fishing input, clears blocked highlights and lets in-session animation completion run independently of text focus. |
| BF-14 | `Assets/Scripts/MapNavigator.cs` | MODIFIED | Update, FixedUpdate (lines 112-117, 119, 132-137) | Guards automatic navigation activation and movement and clears routes when the session ends. |
| BF-14 | `Assets/Scripts/Crafting/CraftingScreen.cs` | MODIFIED | Update (lines 53-54) | Guards the fallback close shortcut while preserving existing UI event handlers. |
| BF-14 | `Assets/Scripts/ShopNMoney/ShopManager.cs` | MODIFIED | Update (lines 83-84) | Guards the fallback close shortcut while preserving existing UI event handlers. |
| BF-14 | `Assets/Scripts/ShopNMoney/ShopScreen.cs` | MODIFIED | Update (lines 62-63) | Guards the fallback close shortcut while preserving existing UI event handlers. |
| BF-14 | `Assets/Scripts/Crafting/RecipeBookUI.cs` | MODIFIED | Update (lines 82-94) | Guards the fallback close shortcut while preserving existing UI event handlers. |
| BF-15 | `Assets/Scripts/Networking/Core/NetworkSessionService.cs` | MODIFIED | Update (119-120) | Samples local text focus early using the existing session service execution order. |
| BF-15 | `Assets/Scripts/Networking/Core/GameplayInputGate.cs` | MODIFIED | CanRead, IsTextInputReserved, ObserveTextFocus, Reset (lines 1-12, 23-62) | Detects active, focused text fields on the current EventSystem selection and reserves text input through focus loss. |
| BF-15 | `Assets/Scripts/Crafting/RecipeBookUI.cs` | MODIFIED | Update (lines 82-85, 87-93) | Preserves the local Escape-to-unfocus fallback and prevents custom close keys or a focus-loss frame from closing the book while editing. |

## UNITY EDITOR MANUAL SETUP CHECKLIST (POST-SPRINT 1)

### 1. Player_Network.prefab Variant (Right-click Player.prefab → Create → Prefab Variant)
- [ ] Name: `Player_Network`
- [ ] Add Component: `NetworkObject` (check "Don't Destroy With Scene" if moving between additive scenes)
- [ ] Add Component: `NetworkTransform` (Owner Authoritative, Interpolate enabled, Position sync only)
- [ ] Add Component: `PlayerNetworkAvatar`
- [ ] Assign `PlayerNetworkAvatar` inspector fields:
  - `Player Movement` → `PlayerMovement` component
  - `Player Stamina` → `PlayerStamina` component
  - `Farm Input Controller` → `FarmInputController` component
  - `Hotbar Controller` → `HotbarController` component
  - `Interact Controller` → `InteractController` component
  - `Item Collector` → `ItemCollector` component
  - `Camera Follow` → `CameraFollow` component
  - `Audio Listener` → `AudioListener` component
  - `Sprite Renderer` → main sprite renderer
  - `Animator` → main animator
- [ ] Remove/Diable legacy singleton scripts if they conflict (ensure `PlayerMovement.Instance` bridge works)

### 2. NetworkSystems GameObject (in Main.unity scene)
- [ ] Create empty GameObject named `NetworkSystems` at scene root
- [ ] Add Component: `NetworkManager` (NGO)
  - `Network Prefabs` → Add `Player_Network` prefab
  - `Network Config` → `Tick Rate` = 60
  - `Connection Approval` = checked
- [ ] Add Component: `UnityTransport` (UTP)
- [ ] Add Component: `NetworkSessionService`
  - `Max Players` = 4
  - `Target Frame Rate` = 60
  - `Network Tick Rate` = 60
- [ ] Add Component: `NetworkPlayerRegistry`
  - `Spawn Points` (Size 4) → Assign 4 empty GameObjects positioned at player spawn locations
- [ ] Add Component: `NetworkBootstrapUI`
  - Assign ALL SerializeField UI references from Canvas hierarchy

### 3. UI Canvas for NetworkBootstrapUI
- [ ] Create Canvas (Screen Space Overlay, Sort Order 1000)
- [ ] Build UI hierarchy matching NetworkBootstrapUI SerializeFields:
  - `lobbyPanel` (GameObject with background Image)
  - `playSoloButton`, `hostCoopButton`, `joinCoopButton` (Buttons with TextMeshPro labels)
  - `joinCodeInput` (TMP_InputField, Character Limit 6, Content Type Alphanumeric)
  - `confirmJoinButton`, `backFromJoinInputButton` (Buttons)
  - `joinCodeDisplayPanel` (GameObject with `joinCodeText` TMP_Text)
  - `copyCodeButton`, `disconnectButton` (Buttons)
  - `statusText`, `playerCountText` (TMP_Text)
  - `loadingIndicator` (optional GameObject with Animator)
- [ ] Drag Canvas onto `NetworkBootstrapUI` inspector fields

### 4. GameNetworkPrefabs.asset (optional, for MPPM Playmode testing)
- [ ] Create → Multiplayer → Game Network Prefabs
- [ ] Add `Player_Network` prefab to list

### 5. Play Solo Verification Checklist
- [ ] Enter Play Mode → NetworkBootstrapUI appears
- [ ] Click "Play Solo (Offline)" → loads Main scene, player spawns, movement works
- [ ] Verify PlayerMovement, PlayerStamina, PlayerMoney, CameraFollow, InteractController, MinimapUI all functional
- [ ] Open Inventory (ESC) → verify no null reference exceptions
- [ ] Exit Play Mode → no errors in Console

---

*Document updated: Post-Sprint 1 Consolidation Complete. Ready for Sprint 2.*
