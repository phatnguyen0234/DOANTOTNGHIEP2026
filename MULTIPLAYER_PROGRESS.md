# MULTIPLAYER MIGRATION PROGRESS LEDGER
**Target:** Unity 6000.5.4f1 | Windows 64-bit | 4-Player Co-op Listen Server (NGO 2.x + Unity Services Relay)

## RESUME POINTER (READ THIS FIRST ON SESSION START)
- **Approved Job:** [TODO] SHOVEL-MATRIX-4 Verify farm shovel animation, ripple rendering, and soil replication in licensed Solo and Host plus Client Play Mode.
- **Approved Job:** [TODO] FARM-COOP-4 Verify both fixes in licensed Solo and Host plus Client Play Mode. Prior resume entries follow.
- **Active Sprint:** Sprint 4 - World Systems & Social Sync
- **Current Task:** [TODO] PLAY-TOOLS-4g Play Mode and MPPM verification
- **Last Completed File:** GAMEPLAY_POINTER_SETUP.md
- **Next Action:** Attach both local components using the guide and run the disposable Solo and Host plus Client matrix in a licensed Unity Editor. Then resume MINE-2e.
- **Runtime Blocker:** Unity 6000.5.4f1 batch startup connected to Licensing Client, then exited 198 with no valid Editor license and missing com.unity.editor.headless. The MINE-2e matrix remains pending.
- **Recipe Popup Follow-up:** [TODO] RECIPE-UI-1d Rendered Play Solo and Host plus remote Client verification.
- **Other Pending Verification:** Verify AUDIO-BGM-1, BF-14, and BF-15 in Unity Play Mode and MPPM. Separate approval is required to gate central Tab/Escape handling in Assets/UIManager/UIManager.cs.
- **Known Blockers / Unity Editor Manual Steps Pending:** Attach `PlaceableNetworkBridge`, `TimeManagerNetworkBridge`, and `ShopNetworkBridge` to `WorldNetworkBridges` in `Main.unity`; create `Bed_Network.prefab` & `CraftingTable_Network.prefab` and register in `GameNetworkPrefabs.asset`; configure `ItemData.placeableType` for Bed, Chest, and CraftingTable items.
- **Post-Merge Bug Audit (2026-12-12):** Last done: `BF-18` (2026-12-20: fishing power bar shows on the first cast; awaits a Play Mode test), `BF-17` (2026-12-20: decor stones = Rock prefabs, other decor = Sickle weeds, no tilling under rocks / bushes / trees; awaits decor regeneration + Play Mode test), `BF-16` (2026-12-20: walk animation restored during L auto-move; awaits a Play Mode test), `BF-13` (2026-12-17: per-player house / store / mine transitions in co-op via local additive areas, S5-T1 scope; awaits an MPPM Host + Client test), `BF-12` (placed Bed = house bed flow + co-op Sleep Vote UI) and `BF-11` (mine transitions); both await a Play Mode test. Bugs `BF-1`..`BF-18` are listed in `POST-MERGE BUG AUDIT` below. Check the task's **Owner** before picking it up, and log every fix in `FILE MODIFICATION LOG` with its `BF-x` ID.

## FARM SHOVEL MATRIX
- Baseline: feature/multiplayer at b861d12f9eedf71354fa596db9d9915e346e551e. 15 staged paths and one pre-existing untracked file. Prior staged changes remain staged.
- [DONE] **SHOVEL-MATRIX-1 (Large):** Resolve and apply the active shovel profile in FarmInputController.
- [DONE] **SHOVEL-MATRIX-2:** Bind the pending shovel swing to PlayerMovement animation and cancellation.
- [DONE] **SHOVEL-MATRIX-3:** Unity Roslyn compiled Editor and Windows development-player settings with 0 errors and 85 warnings each. All ten shovel ItemData IDs occur once and have one entry in the databases assigned in Main.unity. An isolated C# harness ran 1,207 assertions using production target selection, swing completion, and soil routing methods with Unity and NGO stand-ins. All four facings matched the authored footprint in local, host, and queued client simulations, including a synthetic asymmetric 6x4 profile with a disabled center. The harness covered ineligible centers, revalidation, repeated clicks and callbacks, hotbar changes, cancellation, reach, the missing-profile fallback, and one 2f charge per completed swing. Git whitespace, the original index, and unrelated dirty file hashes were verified.
- [TODO] **SHOVEL-MATRIX-4:** The disposable Unity 6000.5.4f1 batch probe timed out after 35 seconds while licensing had yet to initialize. Verify the authored animation events, ripple rendering, timing of interrupted swings, and soil and fertilizer replication in Play Solo and Host plus remote Client.

## FARM CO-OP DEFECTS
- [DONE] **FARM-COOP-1:** Trace and fix shared soil decisions and rendering.
  - [DONE] `Assets/Scripts/SoilManager.cs`: restore soil and fertilizer together, preserve local terrain under soil, and reconnect day handling on enable.
  - [DONE] `Assets/Scripts/Networking/World/SoilManagerNetworkBridge.cs`: reconcile snapshots and replicate removal.
  - [DONE] `Assets/Scripts/SaveManager.cs`: keep a peer's local save from replacing the host farm snapshot.
- [DONE] **FARM-COOP-2:** Break placed chests and spill contents through host-authoritative drops.
  - [DONE] `Assets/Scripts/Networking/World/ChestNetworkBehaviour.cs`: serialize placed chest transfers and break against the host slots.
  - [DONE] `Assets/Scripts/Inventory/InventoryTransferHelper.cs`: route existing placed chest transfer entry points.
  - [DONE] `Assets/Scripts/Inventory/Chest.cs`: assign placement identity and retire broken chest UI.
  - [DONE] `Assets/Scripts/Inventory/ChestStorage.cs`: persist placement identity and authoritative slot metadata.
  - [DONE] `Assets/Scripts/Drops/ItemDropSpawner.cs`: spawn the chest spill as a rollback-safe batch.
  - [DONE] `Assets/Scripts/Networking/World/PlaceableNetworkBridge.cs`: validate the instance, commit the spill, and restore saved placements.
  - [DONE] `Assets/Scripts/FarmInputController.cs`: prioritize a targeted chest over adjacent rocks.
  - [DONE] `Assets/Scripts/Inventory/ChestUI.cs`: close a pending screen for a despawned chest.
  - [DONE] `Assets/Scripts/Networking/Player/InventoryNetworkBridge.cs`: retain drop quality on authoritative pickup grants.
  - [DONE] `Assets/Scripts/Networking/World/WorldItemNetworkBehaviour.cs`: pass drop quality to the existing pickup grant.
- [DONE] **FARM-COOP-3:** Verified both fixes with Unity's cached Editor and Windows development-player compiler settings (0 errors, 85 warnings each) and standalone NGO IL post-processing (0 errors in both configurations). Git whitespace and serialized farm tilemap and prefab links were checked.
  - An isolated C# harness using production methods with Unity and NGO stand-ins passed 42 assertions. At fixture cell (12, -7, 0), the baseline replicated `Empty` after decay while the host drew grass and the peer retained dry soil. The fix removed the replicated entry, restored the same seasonal ground on both sides, and reconciled stale cells on reentry and against an empty join snapshot. The harness also checked till and water requests from both sender roles, shovel reset, host-only retention, and list clear.
  - A 20-slot chest spilled 21 objects. Wood moved from 190 chest + 95 bag to 186 ground + 99 bag. Stone moved from 7 chest + 198 bag to 7 ground + 198 bag. An empty chest produced one pickup. Injected spawn failure at drop 5 retained the chest and removed the partial spill before retry. Two simulated senders produced one eligible break and one pickup after a capacity refusal, and an old request did not break a replacement. Save records reloaded replacements at two cells empty, preserved 8 wood with quality 2 in an intact placement, and preserved 13 stone in another chest.
- [TODO] **FARM-COOP-4:** The disposable Unity batch probe stopped after 35 seconds waiting for licensing initialization. In licensed Play Mode, record the same farm cell, replicated state, ground tile, and preview on Host and Client for each owner, daily decay, farm reentry, and joining after reset. In Solo and Host plus Client, inventory and ground counts should balance across full and empty chest breaks, races, failed pickups, and re-placement and reload. Rendered views and native NGO transport were not exercised by the harness.

## LOCAL PLAYER TOOLS AND CURSOR
- Baseline: feature/multiplayer at 507f26fa0b053744131c85f636d27fbee372ee51. Index clean, seven tracked paths modified, and untracked local agent content preserved. All eight pre-existing dirty or untracked file hashes matched at verification.
- [DONE] **PLAY-TOOLS-1 (Large):** Matched owner input and physics lock conditions and stopped carried velocity once at lock entry. The old physics return and incomplete swing gating are confirmed in source. Unity gameplay causality remains unverified. Map navigation pauses its stall timer while motion is locked and returns to route guidance on sleep.
- [DONE] **PLAY-TOOLS-2:** Added a configurable local cursor and Unity metadata.
- [DONE] **PLAY-TOOLS-3:** Added a standalone farm and mine tool target highlighter and Unity metadata. It uses an HDR material property block to coexist with existing sprite colors and fades.
- [DONE] **PLAY-TOOLS-3s:** Documented exact Inspector setup in GAMEPLAY_POINTER_SETUP.md.
- [DONE] **PLAY-TOOLS-4f:** Unity Roslyn compiled current sources for Editor and Windows development-player settings, each with 0 errors and 90 warnings. An isolated C# harness passed 41 assertions using stand-ins for Unity input, physics, rendering, and Netcode ownership. Checked Git whitespace for job files and verified prior dirty file hashes. Two disposable batch startup probes timed out after 50 and 110 seconds. The retry logged that licensing had not initialized.
- [TODO] **PLAY-TOOLS-4g:** Wire both components and run the Play Mode and MPPM matrix from the setup guide. Native physics, remote interpolation, rendered tint, and OS cursor behavior have not been exercised.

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

## SHARED MINE FLOOR AND PICKAXE ROUTING (HISTORICAL)
- Baseline: feature/multiplayer at a86cbebc884d94128582e012638a3ba0114e15b9. Index clean. Existing dirty gameplay scripts, tool assets, prefabs, scene and progress edits are preserved.
- [DONE] **MINE-1a (Large):** Diagnose floor isolation, rock variants and pickup.
- [DONE] **MINE-1b1** Assets/Scripts/Rock.cs
- [DONE] **MINE-1b2** Assets/Scripts/Networking/Core/LocalAreaTransition.cs
- [DONE] **MINE-1b3** Assets/Scripts/Networking/Player/PlayerNetworkAvatar.cs
- [DONE] **MINE-1b4a** Assets/Scripts/Mining/Map/MineMapInstance.cs
- [DONE] **MINE-1b4** Assets/Scripts/Mining/Map/MineMapGenerator.cs
- [DONE] **MINE-1b5** Assets/Scripts/Drops/ItemDropSpawner.cs
- [DONE] **MINE-1b6** Assets/Scripts/Networking/World/WorldResourceNetworkBridge.cs
- [DONE] **MINE-1b7** Assets/Scripts/Networking/World/WorldResourceNetworkBridge.Mine.cs
- [DONE] **MINE-1b8** Assets/Scripts/Mining/Core/MineSystem.cs
- [DONE] **MINE-1b9** Assets/Scripts/Mining/Core/MineActionController.cs
- [DONE] **MINE-1b10** Assets/Scripts/PlayerMovement.cs
- [DONE] **MINE-1b11** Assets/Scripts/Networking/Player/PlayerNetworkAvatar.cs
- [DONE] **MINE-1c:** Unity Roslyn compiled Editor and Windows development-player settings with 0 errors and 87 warnings each. Standalone NGO NetworkBehaviour IL post-processing emitted both assemblies with 0 errors. Ten serialized linkage and profile checks and coordinate round-trips at 1,080 mine positions plus two non-mine areas passed. Git whitespace and baseline preservation checks passed.
- **MINE-1d (Superseded by MINE-2e):** Play Solo, Host + remote Client and Unity import verification. Disposable batch startup exited 198 with no valid Unity Editor license and missing com.unity.editor.headless. Play Mode and MPPM did not run.
  - Solo: enter, use Wood and Copper Pickaxes on normal rock and copper ore, collect drops, and return. Repeat from an elevator checkpoint with gold or another harder ore.
  - Co-op: enter the same floor with Host first and with Client first. Check both avatars, movement, swing and impact. Keep the other player on the farm, then on a different mine floor, and check isolation. Exit and reenter a partially mined floor and confirm rock health, breaks, ladder, and uncollected drops.
  - Co-op: use both pickaxes on a shared rock, race the last hit and race collection. Check one drop roll, one inventory grant for each picked-up stack, and farm pickup after returning.
- Scope notes: BF-13's additive presentation and independent return stay in use. Shared layouts, rock health, the break order and uncollected rock drops live for the network session. Enemy combat and reward chests retain their existing local behavior.
- Diagnosis: generated Ground stones use the floor's rock durability (1 on floor 1). MineOre_Copper and MineOre_Gold were authored with maxHits 2 and 4. The missing serialized alias caused ore selection to use the Rock.maxHp default of 100 as a minimum. The mine uses MiningToolData for pickaxe power, tier, range, cooldown and stamina. The farm loads PickaxeConfigDatabase resource damage and area matrices. The pre-existing gameplay hunks in PlayerMovement, Rock, and WorldResourceNetworkBridge match the captured baseline after excluding the mine changes. Eighteen pre-existing dirty paths outside the fixes matched their baseline Git hashes.

## MINE GAMEPLAY RESTORATION
- Baseline: feature/multiplayer at a86cbebc884d94128582e012638a3ba0114e15b9. Index clean, 29 modified tracked paths, and five untracked paths at job start.
- [DONE] **MINE-2a (Large):** Attributed mine hunks against the prior job report and REG-2 ledger. Checked Mine.unity and its floor, map, tilemap, marker, and rock references.
- [DONE] **MINE-2b:** Restore original local generation, mining, and pickup.
  - [DONE] **MINE-2b1:** Assets/Scripts/Mining/Map/MineMapInstance.cs
  - [DONE] **MINE-2b2:** Assets/Scripts/Mining/Map/MineMapGenerator.cs
  - [DONE] **MINE-2b3:** Assets/Scripts/Mining/Core/MineActionController.cs
  - [DONE] **MINE-2b4:** Assets/Scripts/Drops/ItemDropSpawner.cs
  - [DONE] **MINE-2b5:** Assets/Scripts/Rock.cs
  - [DONE] **MINE-2b6:** Assets/Scripts/PlayerMovement.cs
  - [DONE] **MINE-2b7:** Assets/Scripts/Networking/World/WorldResourceNetworkBridge.cs
  - [DONE] **MINE-2b8:** Assets/Scripts/Networking/World/WorldResourceNetworkBridge.Mine.cs
- [DONE] **MINE-2c:** Retain same-floor avatar presence with authored coordinates.
  - [DONE] **MINE-2c1:** Assets/Scripts/Networking/Core/LocalAreaTransition.cs
  - [DONE] **MINE-2c2:** Assets/Scripts/Mining/Core/MineSystem.cs
  - [DONE] **MINE-2c3:** Assets/Scripts/Networking/Player/PlayerNetworkAvatar.cs
- [DONE] **MINE-2d:** Unity Roslyn used current sources and cached Editor and Windows development-player settings. Both compiled with 0 errors and 84 warnings. Standalone NGO IL post-processing emitted both assemblies with 0 errors. Serialized links, static transition and visibility checks, Git whitespace, and 21 pre-existing out-of-scope file hashes were verified.
- Entry evidence: Mine.unity loads MineFloor_01 through MineFloorDatabase. MineMap_OpenChamber has EntryPoint at (-0.5, 10.5, 0) immediately below MineExitLadderOut at (-0.5, 11.5, 0). The prior shared branch used its prefab plan's EntryCell and added 512 units of Y per floor. The fixed path uses the instantiated marker and original BF-13 X offset only. Floor 1 expects (-0.5, 10.5, 0) in Solo and (7999.5, 10.5, 0) in co-op. The previous co-op offset would put the same cell at (7999.5, 522.5, 0) before any fallback.
- Rock evidence: The prior GenerateSharedFloor validated a plan from the prefab asset and built an empty rock list when validation fell back. It bypassed planning on the loaded tilemap. The floor 1 asset has 38 eligible rock cells, 12 eligible ore cells, four reachable exit markers, and targets of 18-24 rocks and 2-4 ore. Both modes now use GenerateFloor on the loaded instance. The particular native validation failure in the reported session and the observed runtime counts remain unverified.
- Kept BF-11 Solo, BF-13 local additive camera and input, the owner-authoritative NetworkTransform, and the existing maxHits serialization compatibility for authored ore. Kept REG-2 farm validation, pickup and observer shake and swing. Reverted the prior job's seeded generation, hit and snapshot RPCs, shared HP and drops, ladder seeding, hit selection and stamina changes. Mine sounds and remote collider effects stay local to each view.
- [TODO] **MINE-2e:** Licensed runtime verification. The previous disposable startup exited 198 with no valid Editor license and missing com.unity.editor.headless. Import and all gameplay checks remain pending.
  - Fresh Play Solo: enter at EntryPoint and record avatar and door coordinates and rock/ore counts. Mine one rock and one ore with the authored Wood/Copper profiles, pick up the drops, descend, exit and reenter.
  - Play co-op twice with disposable saves, Host first and Client first. Record each entry position and each view's rock/ore counts, then verify both observe the other's movement on the same floor.
  - Advance one player to another floor and verify collision, avatar visibility and gameplay independence. Exit and reenter, confirm the original farm return and reacquired visibility, and check that neither owner is moved by the other's transitions.

## GAMEPLAY REGRESSIONS
- Baseline: feature/multiplayer at a86cbebc884d94128582e012638a3ba0114e15b9. Index clean. Main scene, five tool configuration assets, and a font asset already modified. Untracked agent content is outside the job.
- [DONE] **REG-1:** Persist recipe progress and restore inventory silently. Runtime verification is pending.
- [DONE] **REG-2:** Wire shared drops, relay accepted resource effects, and validate collector reach. Runtime verification is pending.
- [DONE] **REG-3:** Replicate tamed animal views through each tamer avatar. Runtime verification is pending.
- [DONE] **REG-4a:** Current sources compiled with Unity Roslyn and cached Editor and Windows development-player settings. Each reported 0 errors and 84 warnings. Recipe Play Mode test source compiled with 0 errors and 0 warnings. An isolated harness with Unity stand-ins passed 10 recipe checks, including legacy migration, a save round-trip, live discovery, and owner-only scroll use. Seven serialized scene and prefab linkage checks passed. Git whitespace checks passed and the original dirty-path diff summary matched the baseline.
- [TODO] **REG-4b:** Run Solo and Host + remote Client gameplay verification. The disposable Unity 6000.5.4f1 Editor process exited 198 before Play Mode. It connected to the Licensing Client but reported the missing com.unity.editor.headless entitlement and no valid Unity Editor license. Unity import, NGO post-processing, and the gameplay test matrix did not run.
  - Solo and co-op: learn an ingredient recipe and a scroll, enter the house, sleep, and return. Verify no repeat popup, then learn a new recipe and check the owner's popup once.
  - Co-op axe and pickaxe separately: remote player hits and breaks a shared farm node. Verify the host and client see the swing, impact, and one shared drop. Alternate collectors, then race pickup and check only the winner receives inventory.
  - Co-op ranch: tame with each role while the other player is away. Enter Barn or Coop and verify one visual per animal and owner-only interaction.

## LOCAL RECIPE PROGRESSION
- [DONE] **RECIPE-UI-1a (Medium):** Traced the Main prefab labels, shared renderer, and the separate live discovery and silent restore changes.
- [DONE] **RECIPE-UI-1b1:** Disable authored labels only within the popup canvas and remove per-recipe description formatting.
- [DONE] **RECIPE-UI-1b2:** Updated the existing batch, queued, scroll, and restore assertions to check output sprites and disabled popup labels.
- [DONE] **RECIPE-UI-1c:** Unity Roslyn compiled Editor and Windows development-player settings with 0 errors and 90 warnings each. The recipe test source compiled. An isolated production-code harness passed 9 assertions and 12 serialized and source checks passed. Previous gameplay file hashes matched.
- [TODO] **RECIPE-UI-1d:** Run the rendered Play Solo and Host plus remote Client cases, including sleep and recipe-book detail. The disposable Editor startup stayed in licensing and timed out after 45 seconds.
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
- [DONE] **BF-16 (Owner: KienVu, regression from 4703fd58):** Auto-move (L, `MapNavigator`) slides the player in the idle pose: `PlayerMovement.UpdateAnimation` sets `Speed` to 0 whenever there is no manual input (`HasManualInput ? moveDirection.magnitude : 0f`), so the walk animation never plays while `autoMoveDirection` drives the body. Before commit 4703fd58 it used `moveDirection.magnitude`. **Fix (code done 2026-12-20, compile-checked with `dotnet build`, awaiting Play Mode test):** `Speed` now uses the manual direction when a key is held, otherwise `autoMoveDirection` (`(HasManualInput ? moveDirection : autoMoveDirection).magnitude`), so Nguyen Binh's manual-input rule is kept and auto-move walks again; `MapNavigator` zeroes `autoMoveDirection` on stop / arrival, which returns the player to idle. Test: open the world map (M), pick a cell, press L → the player walks with the walk animation in the right direction and stops in idle on arrival; L again mid-way → idle; WASD still animates as before.
- [DONE] **BF-17 (Owner: KienVu):** The Hoe tills cells that hold a rock, a bush or a tree (`FarmInputController.CanTillCell` only checks ground, structures and water), so seeds end up planted under them. The small decor of `MainMapDecorator` (stones, flowers, weeds, leaves, mushrooms, twigs) is a bare sprite with no collider: it cannot be broken or cut, and stays drawn over tilled soil and crops. **Fix (code done 2026-12-20, compile-checked with `dotnet build` for the game and Editor assemblies, awaiting the decor regeneration + Play Mode test):** (1) `FarmInputController.CanTillCell` refuses a cell whose center is covered by an unbroken `Rock`, an uncut `Bush` or a solid `Tree` collider (hand-placed or generated), so those must be cleared first; (2) `MainMapDecorator` step 3 places the existing farm stone prefabs (`Assets/Prefabs/Rock/Ground stones*`, one per stone sprite: Rock layer, solid collider, pickaxe, drop table) instead of bare stone sprites, so they get the existing per-cell save (`SoilManager.rockCells` / `FarmData.rockCells`) and co-op sync (`WorldResourceNetworkBridge`); every other small decor (flowers, weeds, leaves, mushrooms, twigs) becomes a weed: Bush layer, 0.9x0.9 trigger over its cell, `Bush` with `maxHp` 1 (one Sickle swing) and `GroundCover`; cells that already hold a Rock / Tree are skipped (one resource per cell); a new menu `Tools/Map/Regenerate Decor (seed 2026)` keeps the default layout; (3) new `GroundCover` (also on generated bush clusters): cutting is not saved, so on a reload a weed would reappear over farmed soil; it listens to `Tilemap.tilemapTileChanged` and removes itself when its cell is tilled / seeded / growing (Solo, Host and Clients). Known limits: cut weeds and bushes that were not tilled come back when Main.unity reloads; Sickle cuts are local to each machine (as before); generated stumps / logs still do not block the Hoe. To apply: pull the working main first, open Main.unity, run `Tools > Map > Regenerate Decor (seed 2026)` and save the scene. Test: hoe on a stone / weed / bush / tree → nothing happens; pickaxe the stone, sickle the weed → the cell can be tilled and planted; enter the house and come back (Play Solo) → no weed over the crop.
- [DONE] **BF-18 (Owner: Tuan Anh):** The fishing power bar does not appear on the first cast. `Powerbar` is inactive in `Main.unity`, so `FishingPowerBarUI.Awake` first runs inside `Show()` and its `Hide()` call closes the bar immediately. **Fix (2026-12-20, awaits a Play Mode test):** `Awake` only hides the bar when no follow target is set.
- [TODO] **BF-8 (Owner: TBD, multiplayer scope):** `private void OnDestroy()` hides `NetworkBehaviour.OnDestroy()` (CS0114) in `TimeManagerNetworkBridge` (line 114), `ShopNetworkBridge` (line 94) and `PlaceableNetworkBridge` (line 130) → NGO base cleanup is skipped.
- [TODO] **BF-9 (Owner: TBD):** `CraftingScreen.ReturnItemsToPlayer` (line 253) uses `FindAnyObjectByType<PlayerMovement>(FindObjectsInactive.Include)` → overflow drops can spawn at the inactive legacy `Player` in `Main.unity` (or at a remote avatar) instead of the local player.
- [TODO] **BF-10 (Owner: TBD):** The inactive legacy `Player` prefab instance is still in `Main.unity`; remove it once nothing depends on it.

### Already Planned (Not Counted as Bugs)
- `RanchManager` and `FishingMinigame` are local-only (S4-T4, S4-T5); only the Host loads `save.json` in multiplayer (S5-T2).

## FILE MODIFICATION LOG (FOR THESIS & CODE REVIEW)
| Sprint/Task | File Path | Status | Modified Methods & Line Ranges | Technical Summary |
|-------------|-----------|--------|-------------------------------|-------------------|
| SHOVEL-MATRIX-1 | `Assets/Scripts/FarmInputController.cs` | MODIFIED | Pending targets (57), `OnDisable` (141-145), `Update` (196), `Use` (485), `CanShovel` and `Shovel` (524-544), `CancelShovelSwing` and `OnShovelAnimationComplete` (1360-1388) | Resolve the active profile and snapshot eligible cells for the ripple and completion. |
| SHOVEL-MATRIX-2 | `Assets/Scripts/PlayerMovement.cs` | MODIFIED | Swing state (71-73), `OnNetworkDespawn` (124), `ResetMovementLocks` (223), `TryUseShovel`, `LateUpdate`, `CancelShovelSwing`, and `OnShovelAnimationComplete` (602-657) | Bind the swing to its farm controller, discard interrupted swings, and charge 2f once on completion. |
| FARM-COOP-1 | `Assets/Scripts/SoilManager.cs` | MODIFIED | `Awake`, `Start`, `OnEnable`, `OnDisable`, `SubscribeToDay` (33-66); `Tilled` (86-108); `GetTile` (183-190); `HandleNewDay` (217-287); `ClearSoil`, `ReBuildFarm`, `PaintSoil`, `InCurrentSeason`, `RestoreGround` (305-376); `RemoveNetworkTileState`, `ApplyNetworkTileState` (471-538) | Restore underlying terrain and reconcile farm presentation. |
| FARM-COOP-1 | `Assets/Scripts/Networking/World/SoilManagerNetworkBridge.cs` | MODIFIED | `SyncAllFromSoilManager` (219-241); `ClearCropTileServerRpc`, `ClearSoilServerRpc`, `UpsertCell` (370-409); `OnSoilTilesChanged`, `HydrateAllFromNetworkList` (430-477) | Publish active cells and authoritative removals, and reconcile absent cells. |
| FARM-COOP-1 | `Assets/Scripts/SaveManager.cs` | MODIFIED | `LoadGame` (301-310) | Load farm save data on the host or in offline mode. |
| FARM-COOP-2 | `Assets/Scripts/FarmInputController.cs` | MODIFIED | `Pickaxe` (1229-1230) | Prioritize a chest under the cursor. |
| FARM-COOP-2 | `Assets/Scripts/Inventory/Chest.cs` | MODIFIED | Placement fields and lifecycle (41-104); `CanInteract` (160-164); `InitializePlacement`, `RetirePlacement` (267-285) | Use a placement ID and retire the old inventory and UI on break. |
| FARM-COOP-2 | `Assets/Scripts/Inventory/ChestStorage.cs` | MODIFIED | Save and snapshot fields (11-43); `Store`, `ForgetPlacement`, `GetPlacedChests`, `ApplyPlacedSlotMetadata` (83-144); `CaptureAll`, `ToSaveData`, `LoadFromSave` (175-253) | Persist placement identity and host slot data, and remove a broken placement record. |
| FARM-COOP-2 | `Assets/Scripts/Inventory/ChestUI.cs` | MODIFIED | `OnPush` (104-105); `CloseRemovedChest` (179-185) | Disable stale slots and close the removed chest screen. |
| FARM-COOP-2 | `Assets/Scripts/Inventory/InventoryTransferHelper.cs` | MODIFIED | `TransferBetweenSlots` (17-18); `TransferHalf` (75-76); `TransferOne` (109-110); `QuickTransferItem` (144-145); `TransferAll` (171-172) | Route existing UI entry points to host transactions for placed chests. |
| FARM-COOP-2 | `Assets/Scripts/Networking/World/ChestNetworkBehaviour.cs` | MODIFIED | Placement state and network lifecycle (6-97); `RequestOpenServerRpc`, `SyncChestSlotsServerRpc` (119-172); transfer and break methods (175-287); `OpenResultClientRpc` (313-330); slot callbacks and initialization (351-414) | Serialize transfers and break against authoritative slots and close stale UI. |
| FARM-COOP-2 | `Assets/Scripts/Networking/World/PlaceableNetworkBridge.cs` | MODIFIED | `OnNetworkSpawn`, `LateUpdate`, `OnNetworkDespawn`, `OnDestroy` (111-155); `IsPlacedChestAtCell` (178-188); placement and removal paths (263-503) | Restore saved placements and key reclaim to the target instance and a successful spill. |
| FARM-COOP-2 | `Assets/Scripts/Drops/ItemDropSpawner.cs` | MODIFIED | `TrySpawnChestSpill` (146-193) | Spawn one drop per occupied slot plus a pickup, or roll back the whole spill. |
| FARM-COOP-2 | `Assets/Scripts/Networking/Player/InventoryNetworkBridge.cs` | MODIFIED | `TryAddItemServer` (537-582) | Preserve quality in the existing capacity-checked grant. |
| FARM-COOP-2 | `Assets/Scripts/Networking/World/WorldItemNetworkBehaviour.cs` | MODIFIED | `RequestPickupServerRpc` (145) | Pass drop quality through the existing pickup path. |
| RECIPE-UI-1b2 | Assets/Tests/RecipePlayMode/RecipeProgressionTests.cs | Modified | Batch, scroll, and restore cases (54-161), MakeRecipe and icon assertion helpers (172-217) | Check output sprites and inactive notification labels while retaining progression assertions. |
| RECIPE-UI-1b1 | Assets/Scripts/Crafting/RecipeUnlockPopupUI.cs | Modified | OnEnable (28-41), GatherAndDisplayBatch (90-116) | Disable notification labels within the popup and keep only output icon rendering. |
| PLAY-TOOLS-4e | GAMEPLAY_POINTER_SETUP.md | Modified | 14 | Match the verified Main scene database order. |
| PLAY-TOOLS-4d | Assets/Scripts/MapNavigator.cs | Modified | FixedUpdate (145-150), CheckStuck (274-282) | Retain manual route guidance on sleep and pause stuck detection during intentional movement locks. |
| PLAY-TOOLS-4c | Assets/Scripts/PlayerMovement.cs | Modified | IsMovementSuppressed (476-482) | Expose the same lock check to local map navigation. |
| PLAY-TOOLS-4b | Assets/Scripts/ToolTargetHighlighter.cs | Modified | FindFarmTarget and IsRegisteredTarget (243-267) | Use the same stable resource position as server reach validation. |
| PLAY-TOOLS-4a | Assets/Scripts/ToolTargetHighlighter.cs | Modified | FindTarget (107-111) | Check the sprite renderer's enabled state and GameObject activity using supported APIs. |
| PLAY-TOOLS-3s | GAMEPLAY_POINTER_SETUP.md | Created | 1-24 | Document Inspector wiring, cursor import and reset, and the gameplay verification matrix. |
| PLAY-TOOLS-3m | Assets/Scripts/ToolTargetHighlighter.cs.meta | Created | 1-2 | Record the Unity script asset GUID. |
| PLAY-TOOLS-3 | Assets/Scripts/ToolTargetHighlighter.cs | Created | Awake and lifecycle (56-77), FindTarget and IsBlocked (79-127), FindMineRock (154-191), FindFarmTarget and footprint validation (192-306), SetHighlight (308-332) | Resolve local hovered resources and apply a reversible sprite tint. |
| PLAY-TOOLS-2m | Assets/Scripts/GameCursorController.cs.meta | Created | 1-2 | Record the Unity script asset GUID. |
| PLAY-TOOLS-2 | Assets/Scripts/GameCursorController.cs | Created | Update (17-35), OnDisable and RestoreDefault (37-45) | Apply the configured cursor for the ready local avatar and restore the default on exit. |
| PLAY-TOOLS-1 | Assets/Scripts/PlayerMovement.cs | Modified | Update (293-341), IsMovementSuppressed (476-482), FixedUpdate (484-521) | Share movement lock checks and discard carried velocity once when the owner enters a lock. |
| MINE-2b1 | Assets/Scripts/Mining/Map/MineMapInstance.cs | Modified | CollectSpawnPoints (59-99); removed IsActiveInMap (old 107-115) | Collect active markers on the instantiated floor only. |
| MINE-2b2 | Assets/Scripts/Mining/Map/MineMapGenerator.cs | Modified | ClearCurrentMap (42-49), GenerateFloor (51-169), SpawnRocksForCells (384-410) | Restore original per-floor retry and generation on the live Grid and use the authored entry transform. |
| MINE-2b3 | Assets/Scripts/Mining/Core/MineActionController.cs | Modified | TryMineRockAtMouse (105-145), FindRockAtPoint (181-207) | Restore local single-target MiningToolData selection and hit processing. |
| MINE-2b4 | Assets/Scripts/Drops/ItemDropSpawner.cs | Modified | SpawnDrop (72-111); removed SpawnSharedMineDrops (old 118-131) | Restore BF-13 mine-scene drop ownership and pickup. |
| MINE-2b5 | Assets/Scripts/Rock.cs | Modified | Hit (79-123); removed ApplySharedMineHealth (old 127-149) | Restore local rock HP and drops, preserving authored maxHits compatibility and REG-2 observer shake. |
| MINE-2b6 | Assets/Scripts/PlayerMovement.cs | Modified | UsingPickaxe (661-680), OnCompletePickaxe (708-716) | Restore pre-job stamina handling while preserving the REG-2 owner guard and resource swing effects. |
| MINE-2b7 | Assets/Scripts/Networking/World/WorldResourceNetworkBridge.cs | Modified | WorldResourceNetworkBridge (70), OnNetworkSpawn (105-118) | Remove mine seed initialization and keep REG-2 farm authority and feedback. |
| MINE-2b8 | Assets/Scripts/Networking/World/WorldResourceNetworkBridge.Mine.cs and .meta | Removed | Removed file (1-127) and companion .meta (1-2) | Remove the prior job mine snapshot, hit and drop RPC partial. |
| MINE-2c1 | Assets/Scripts/Networking/Core/LocalAreaTransition.cs | Modified | ExitToFarm (143-177), EnterMineFloor (210-214), HandleSceneLoaded (222-243), TeleportLocalPlayer (358-374) | Retain the BF-13 X offset and presentation, teleport only the owner to the generated entry, and clear presence on farm return. |
| MINE-2c2 | Assets/Scripts/Mining/Core/MineSystem.cs | Modified | LoadFloor (100-206), HandleRockBroken (371-385), removed ApplySharedMineSnapshot and ApplySharedMineRock (old 363-386) | Generate every floor locally, then publish co-op avatar presence and keep the original Solo path. |
| MINE-2c3 | Assets/Scripts/Networking/Player/PlayerNetworkAvatar.cs | Modified | OnNetworkDespawn (132-142), SetMineFloor and LateUpdate (235-251), UpdateInstancedAreaVisibility and UpdateMineCollisions (259-300), UpdateAnimatorFromSyncedDirection (312-325), BroadcastWorldSfx (413-419) | Use owner-written floor presence, render same-floor peers from NetworkTransform, and keep mine observers non-solid and mine sound local. |
| MINE-1b11 | Assets/Scripts/Networking/Player/PlayerNetworkAvatar.cs | Modified | PlayWorldSfxClientRpc (428-429) | Keep relayed pickaxe and combat audio on the originating mine floor. |
| MINE-1b10 | Assets/Scripts/PlayerMovement.cs | Modified | UsingPickaxe, OnCompletePickaxe (61, 667, 715-716) | Avoid charging the farm stamina cost after a mine swing. |
| MINE-1b9 | Assets/Scripts/Mining/Core/MineActionController.cs | Modified | TryMineRockAtMouse, FindRockAtPoint, FindMineRock (123-124, 127-139, 144, 150-163, 204-205, 213-214, 216, 227-233) | Keep the mine pickaxe profile and route eligible same-scene collider hits through the shared rock index. |
| MINE-1b8 | Assets/Scripts/Mining/Core/MineSystem.cs | Modified | LoadFloor, ApplySharedMineRock, HandleRockBroken (32, 40, 125-133, 142, 151-159, 178-179, 209, 363-386, 423-432, 434, 437-440) | Load, teleport and hydrate the local floor view, preserving ladder progression across entries. |
| MINE-1b7 | Assets/Scripts/Networking/World/WorldResourceNetworkBridge.Mine.cs | New | SharedMineSeed, GetMineFloorState, RequestMineSnapshot, HitMineRockServerRpc, MineSnapshotClientRpc, ApplyMineHitClientRpc (1-127) | Serialize rock damage and breaks on the server and send snapshots to later entrants. Added companion .cs.meta (1-2). |
| MINE-1b6 | Assets/Scripts/Networking/World/WorldResourceNetworkBridge.cs | Modified | OnNetworkSpawn (70, 112, 114) | Initialize session-scoped mine state in the existing Main scene bridge. |
| MINE-1b5 | Assets/Scripts/Drops/ItemDropSpawner.cs | Modified | SpawnDrop, SpawnSharedMineDrops, TrySpawnNetworked (73-77, 82-83, 118-131) | Use the existing server-authoritative WorldItem spawn and pickup path for shared mine rock drops. |
| MINE-1b4 | Assets/Scripts/Mining/Map/MineMapGenerator.cs | Modified | GenerateFloor, GenerateSharedFloor, GetSharedRockLayout, SelectPlan, SelectRockSpawns, SpawnRocksForCells (24-43, 66, 73-91, 118-121, 123, 125, 127-128, 147-148, 171-228, 301, 441, 443-452, 454, 459-463, 465-472) | Build a common seeded layout and stable rock indices from existing floor assets. |
| MINE-1b4a | Assets/Scripts/Mining/Map/MineMapInstance.cs | Modified | CollectSpawnPoints, IsActiveInMap (60-64, 76-77, 81, 107-115) | Read authored spawn points from the map prefab on a server that is outside the mine. |
| MINE-1b3 | Assets/Scripts/Networking/Player/PlayerNetworkAvatar.cs | Modified | UpdateInstancedAreaVisibility, UpdateAnimatorFromSyncedDirection (235, 239, 243, 247-249, 299-306) | Show remote avatars and movement only when their mine floor matches the local floor. |
| MINE-1b2 | Assets/Scripts/Networking/Core/LocalAreaTransition.cs | Modified | GetAreaOffset, GetLocalAreaSceneAt, GetMineFloor, GetMineFloorOffset, SetMineFloor, HandleSceneLoaded, ClearState, TeleportLocalPlayer (17-18, 29-32, 43, 58, 182, 195-197, 201, 204-213, 215-222, 249-250, 367, 469, 471-472, 479) | Give each mine floor separate coordinates and keep additive entry, camera and farm return local. |
| MINE-1b1 | Assets/Scripts/Rock.cs | Modified | maxHp, Hit, ApplySharedMineHealth (5, 17, 81-84, 127-149) | Restore serialized mine ore durability and apply shared health without duplicate drops. |
| REG-1 | Assets/Tests/RecipePlayMode/RecipeProgressionTests.cs | Modified | RestoringSavedRecipeProgressDoesNotQueueUnlocks (129-165) | Cover legacy migration, JSON round-trip, silent hydration, and a subsequent new notification. |
| REG-3 | Assets/Prefabs/Player/Player_Network.prefab | Modified | Added component and reference (74-76, 239-250) | Register the ranch bridge on the player network variant. |
| REG-3 | Assets/Scripts/Networking/World/RanchVisibilityNetworkBridge.cs.meta | New | Script GUID (1-2) | Register the ranch visibility script. |
| REG-3 | Assets/Scripts/Networking/World/RanchVisibilityNetworkBridge.cs | New | AnimalView, publication, replica lifecycle (1-147) | Replicate one read-only view per tamer record to current and joining peers. |
| REG-3 | Assets/Scripts/Ranch/WildAnimal.cs | Modified | adopted, CanInteract, Interact (16, 74-78, 115-125) | Prevent a second adoption before the wild object is destroyed. |
| REG-3 | Assets/Scripts/Ranch/RanchManager.cs | Modified | Ranch accessors, AddAnimal, AdoptWild, FindSpecies, FindHouse (52-54, 384-408, 488-490) | Keep tamed ownership local and publish only successful tames. |
| REG-3 | Assets/Scripts/Ranch/RanchData.cs | Modified | AnimalRecord.wasTamed (20) | Keep a backward-compatible origin marker for tamed animals. |
| REG-2 | Assets/Scripts/Networking/World/WorldItemNetworkBehaviour.cs | Modified | RequestPickupServerRpc, IsCollectorInRange (113-186) | Validate the ready drop and sender proximity before a single recipient gets inventory credit. |
| REG-2 | Assets/Scripts/Networking/World/WorldResourceNetworkBridge.cs | Modified | HitTreeServerRpc, HitRockServerRpc, PlayRockHitClientRpc, PlayResourceSwingClientRpc, TryResolveResourceActor, ApplyTreeNodeToLocal (168-282, 402-428) | Validate the resource actor, relay presentation, and keep damage and drop generation on the server. |
| REG-2 | Assets/Scripts/PlayerMovement.cs | Modified | OnAxeAnimationComplete, OnCompletePickaxe, PlayRemoteResourceSwing, LeafEffect, RockEffect, PlayResourceEffect (652-659, 708-716, 771-811) | Reuse authored tool clips without charging an observing player stamina. |
| REG-2 | Assets/Scripts/Rock.cs | Modified | PlayHitShake (123-139) | Play observer shake around the rock rest position. |
| REG-2 | Assets/Scripts/Tree.cs | Modified | Init, PlayHitFeedback, Shake, GetDropPosition (31-47, 67-85, 111-118, 138-141) | Replicate final-hit feedback and anchor tree drops at the original node. |
| REG-2 | Assets/Prefabs/COT TRUYEN/ItemDropSpawner.prefab | Modified | worldItemPrefab (47) | Use the registered network drop variant. |
| REG-1 | Assets/Scripts/SaveManager.cs | Modified | CaptureAndWrite (156-160), LoadGame (230-232, 279-290) | Preserve recipe progress through existing save entry points and hydrate inventory without discovery. |
| REG-1 | Assets/Scripts/SaveData.cs | Modified | recipeProgressData and RecipeProgressData (11, 22-28) | Add optional recipe progress to existing saves. |
| REG-1 | Assets/Scripts/Crafting/PlayerRecipeManager.cs | Modified | CheckForAutoUnlocks, CaptureProgress, RestoreProgress, CaptureRecipeKeys, GetRecipeKey (107-233) | Capture learned and discovered progress and restore without discovery notifications. |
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
| BF-16 | `Assets/Scripts/PlayerMovement.cs` | MODIFIED | `UpdateAnimation` (lines 553-554) | `[MP-HOOK]` walk animation `Speed` falls back to `autoMoveDirection` when there is no manual input, so `MapNavigator` auto-move (L) no longer slides in the idle pose |
| BF-17a | `Assets/Scripts/FarmInputController.cs` | MODIFIED | `CanTillCell` (lines 756-757); new `HasObstacleAtCell` (lines 761-780) | `[MP-HOOK]` no tilling under an unbroken Rock, an uncut Bush or a solid Tree collider |
| BF-17b | `Assets/Scripts/GroundCover.cs` | NEW | Whole file (lines 1-85): `SetCell`, `ResetStaticState`, `OnEnable`, `OnDisable`, `Start`, `HandleTilesChanged`, `IsFarmed` | Generated weeds / bushes remove themselves on farmed cells (tilled, seeded, growing), heard through `Tilemap.tilemapTileChanged` on every machine |
| BF-17c | `Assets/Editor/MainMapDecorator.cs` | MODIFIED | `RockPrefabFolder` (line 16); `stonePrefabs` (line 32); `RegenerateRandom` / new `RegenerateDefaultSeed` / new `Regenerate` (lines 35-48); `Decorate` step 3 (lines 140-142, 163-178); `LoadAssets` (lines 214-222); `PlaceBushCluster` (line 273); new `MakeCuttable` (lines 278-298); `CellCenter` + new `LayoutCell`, `ResourceCells` (lines 443-457) | Decor stones are the farm Rock prefabs, other small decor are one-swing Sickle weeds with `GroundCover`, one resource per cell, fixed-seed regenerate menu |
| BF-18 | `Assets/Scripts/Fishing/UI/FishingPowerBarUI.cs` | MODIFIED | `Awake` (lines 50-52) | Skip the initial `Hide()` when `Awake` is triggered by the first `Show()` |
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
| UI-CHAR-1 | `Assets/Resources/Prefabs/UI/Screens/CharacterScreen.prefab` | MODIFIED | Removed Tab_Stats and StatsDetailTabContent; Tab_Equipment is now a static header | Remove the detailed character stats view; equipment slots and quick summary stay. |
| UI-CHAR-1 | `Assets/Scripts/UI/Character/CharacterInventoryPanel.cs` | MODIFIED | ConfigureReferences, OnEnable, RefreshAll; removed SelectTab, BindTabButtons, RefreshDetailStats | Drop tab switching and the 24-row detail list. |
| UI-CHAR-1 | `Assets/Scripts/UI/Character/CharacterScreen.cs` | MODIFIED | characterPanel tooltip | Update the description only. |
| UI-CHAR-1 | `Assets/Scripts/Editor/CharacterStatsSetupBuilder.cs` | MODIFIED | BuildCharacterScreenPrefab; CreateTabButton -> CreateHeaderBar | Rebuilding the prefab no longer recreates the detail tab. |
| UI-CHAR-1 | `Assets/Scripts/Editor/CharacterStatsVerificationRunner.cs` | MODIFIED | Test_PHASE5_CharacterInventoryPanelUI | Remove the assertions for the deleted tab. |
| UI-TOOLTIP-1 | `Assets/Scripts/Tooltips/ItemTooltipTrigger.cs` | MODIFIED | RefreshTooltip | Item tooltips show the item name only (removed weapon, mining tool and equipment stat lines). |
| UI-FISH-1 | `Assets/Resources/Prefabs/UI/Screens/FishingScreen.prefab` | MODIFIED | Sprites, sizes and colors of Bg, TrackArea, PlayerBar, FishIcon, ProgressBarBackground, ProgressFill, Background; added TrackFrame, ContentPlate, TitlePlate | Replace flat placeholder colors with Farm RPG pack art. No script changes. |
| UI-FISH-1 | `Assets/Sprites/UI/Fishing/*.png` | NEW | fishing_panel, fishing_slot, fishing_catch_bar, fishing_progress_frame, fishing_progress_fill | Pieces cropped from the Farm RPG UI sheets with 9-slice borders. |
| MERGE-UI-1 | `Assets/Scenes/Main.unity` | MODIFIED | RecipeNotification (1) m_IsActive | Merge tuananh/main-before-clean (PR #65) into tuananh/adjust-ui; keep the recipe popup active. |
| MERGE-UI-1 | `Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF - Fallback.asset` | MODIFIED | Whole asset | Reset the dynamic fallback atlas to its empty state; TMP refills it at runtime. |
| MERGE-UI-1 | `Assets/_Recovery/0 (7).unity` | REMOVED | Scene and .meta | Drop the Unity crash-recovery scene brought in by the merge. |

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
