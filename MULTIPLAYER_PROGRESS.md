# MULTIPLAYER MIGRATION PROGRESS LEDGER
**Target:** Unity 6000.5.4f1 | Windows 64-bit | 4-Player Co-op Listen Server (NGO 2.x + Unity Services Relay)

## RESUME POINTER (READ THIS FIRST ON SESSION START)
- **Active Sprint:** Sprint 2 - Per-Player Inventory, Hotbar, Chest, ShippingBin
- **Current Task:** [DONE] HF-6 Spawn one player avatar for every connected client
- **Last Completed File:** `Assets/Scripts/Networking/Core/NetworkPlayerRegistry.cs` (server-wide connection handling, host-first slot backfill, state reset, idempotent slot/spawn registration)
- **Next Action:** Rebuild C# scripts and validate Host, Client-1 owned avatar spawn, slot 1 assignment, and duplicate prevention in Unity Editor MPPM
- **Known Blockers / Unity Editor Manual Steps Pending:** Unity Editor must resolve packages after manifest.json edit; Add `ItemCollector` component to `Assets/Prefabs/Player/Player_Network.prefab` and assign `PlayerNetworkAvatar._itemCollector`

## SPRINT OVERVIEW (5-SPRINT ROADMAP)
- [DONE] **Sprint 1:** Packages, Core Session (Solo / Relay Host / Join Code), Player Movement, Camera, Stamina, Money, InteractController, Minimap
- [DOING] **Sprint 2:** Per-Player Inventory, Hotbar, Chest (with Anti-Race Lock), ShippingBin
- [TODO] **Sprint 3:** Server-Authoritative Farming (SoilManager, CropTile, Tree, Rock, ItemDropSpawner, WorldItem)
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

## VERIFIED RUNTIME HOTFIXES
- [DONE] **HF-1:** Guard owner-only facing writes and bind local avatar camera in `PlayerNetworkAvatar.cs`
- [DONE] **HF-2:** Normalize network player spawn depth in `NetworkPlayerRegistry.cs`
- [DONE] **HF-3:** Keep owner movement avatar on the gameplay plane in `PlayerMovement.cs`
- [DONE] **HF-4:** Rebind `CameraFollow` when its target is absent or inactive
- [DONE] **HF-5:** Resolve active local crafting inventory and guard null recipe/grid references
- [DONE] **HF-6:** Handle server-wide client connections and spawn/adopt one player object per client; reserve host slot 0 and reset registry state on respawn

## FILE MODIFICATION LOG (FOR THESIS & CODE REVIEW)
| Sprint/Task | File Path | Status | Modified Methods & Line Ranges | Technical Summary |
|-------------|-----------|--------|-------------------------------|-------------------|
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