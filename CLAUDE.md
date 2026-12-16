# CLAUDE.md - PROJECT INSTRUCTIONS FOR AI AGENTS
## DOANTOTNGHIEP2026 - Unity 6 Multiplayer Migration

---

### PROJECT SPECIFICATIONS
- **Unity Version:** 6000.5.4f1 (Unity 6)
- **Platform:** Windows 64-bit
- **Target Architecture:** 4-Player Co-op Listen Server (Host-Client) modeled after **Stardew Valley**
- **Networking Stack:** Netcode for GameObjects (NGO) 2.x + Unity Services Relay + Multiplayer Playmode (MPPM)
- **Input System:** Unity Input System 1.19.0 (new input system)
- **UI Framework:** BlitzyUI (third-party, already integrated)

---

### REFERENCE DOCUMENTS (READ FIRST)
1. **`MULTIPLAYER_AUDIT_AND_ARCHITECTURE.md`** - Complete codebase audit (1,663 lines). Contains:
   - All 140 game-authored scripts classified (KEEP/MODIFY/REPLACE/NEW)
   - Exact save data schemas, singleton list, UnityEngine.Random usage
   - 5 critical multiplayer bottlenecks + technical debt
   - 5-sprint implementation roadmap

2. **`MULTIPLAYER_PROGRESS.md`** - Live task ledger. **READ THIS FIRST** on every session start to find the `RESUME POINTER` and continue from the active `[DOING]` or next `[TODO]` task.

---

### SOURCE PRIORITY HIERARCHY
1. **`MULTIPLAYER_PROGRESS.md`** - Live task tracker and modification log
2. **`MULTIPLAYER_AUDIT_AND_ARCHITECTURE.md`** - Official codebase audit
3. **Graphify outputs** (`GRAPH_REPORT.md`, `graph.json`) - Architectural references
4. **Source code files** - Final authority for implementation
5. **AI assumptions** - Lowest priority

**Rule:** Never override higher-priority sources with lower-priority inferences.

---

### TECHNICAL & ANTI-HALLUCINATION RULES (MANDATORY)

#### 1. Reference Existing Audit
- **Do NOT re-scan the whole project.** Read only the specific `.cs` files you are about to modify.
- `MULTIPLAYER_AUDIT_AND_ARCHITECTURE.md` already contains the complete codebase map.

#### 1.1 Graphify-First Analysis
- If `graphify-out` exists, use Graphify outputs as the primary architectural reference.
- Use `GRAPH_REPORT.md` and `graph.json` before opening multiple source files.
- Do not regenerate Graphify unless:
  - outputs are missing
  - significant code changes occurred
  - user explicitly requests a rebuild
- Use Graphify for:
  - dependency tracing
  - impact analysis
  - architecture reviews
  - coupling analysis

#### 1.2 Graphify Source Policy
- Graphify outputs are architectural references only.
- Source code remains the final authority for implementation details.
- If Graphify conflicts with source code, verify the actual files before making changes.

#### 2. Read Before Edit
- **Always `Read` the full target `.cs` file before editing it.**
- Never guess method signatures, field names, or line numbers.

#### 2.1 Scope Control
- Never scan the entire repository unless explicitly requested.
- Restrict analysis to:
  - active task
  - affected files
  - direct dependencies
- Prefer module-level analysis over project-wide analysis.
- Avoid opening large numbers of files when Graphify already provides the required architectural context.

#### 3. Unity 6000.5.4f1 & NGO 2.x Rules
- **NEVER use `NetworkVariable<string>`** or pass `ScriptableObject` references in `NetworkVariable` or `ServerRpc`/`ClientRpc`.
- **Always use `FixedString64Bytes`** (`Unity.Collections`) for IDs and resolve via `ItemDatabase.Instance.GetItemById()`.
- **Use Owner-Authoritative `NetworkTransform`** (`Unity.Netcode.Components`) for `PlayerMovement` so local movement runs smoothly at 60 FPS with zero input latency.
- **Use `FindFirstObjectByType<T>()` / `FindObjectsByType<T>(FindObjectsSortMode.None)`** instead of deprecated `FindObjectOfType<T>()`.

#### 4. Windows 64-Bit Stability Rules
- Enforce `Application.runInBackground = true;` on boot so Windows 64-bit Host never freezes network ticks when unfocused.
- Set smooth 60 FPS / 60Hz tick pacing:
  - `Application.targetFrameRate = 60` when `QualitySettings.vSyncCount == 0`
  - `NetworkManager.NetworkConfig.TickRate = 60`
- Bind `Play Solo` mode to `127.0.0.1` so offline singleplayer works without internet or Windows Firewall prompts.

#### 5. Language & Code Style
- **100% English** for all C# code, XML summaries (`/// <summary>`), comments, `[Header]`, `[Tooltip]`, `Debug.Log`, and Markdown progress docs.

---

### WORKLOAD MANAGEMENT
Before starting any task:
- Estimate complexity:
  - Small
  - Medium
  - Large
  - Very Large

For Large or Very Large tasks:
- Break work into phases.
- Complete one phase at a time.
- Save progress before continuing.
- Prefer incremental execution.

Rules:
- Never perform repository-wide migration work in a single execution.
- Never attempt large-scale architecture reviews in a single execution.
- Prefer multiple completed phases over one unfinished large task.

---

### ATOMIC CHECKPOINT PROTOCOL (MANDATORY FOR EVERY SUB-TASK)
1. **Mark `[DOING]`:** Before reading/editing code for a sub-task, update its status to `[DOING]` in `MULTIPLAYER_PROGRESS.md` and update the `RESUME POINTER` block.
2. **Execute & Verify:** Read target files, write clean code, and verify syntax/references.
3. **Mark `[DONE]` Immediately:** As soon as that single file/sub-task is written, immediately update `MULTIPLAYER_PROGRESS.md` (`[DOING]` -> `[DONE]`), log the created/modified file path, and advance `RESUME POINTER` to the next `[TODO]` task **BEFORE** starting the next file.
4. **Never Batch Without Saving Progress:** Never complete 3–4 files before updating `MULTIPLAYER_PROGRESS.md`. If context fills up or the session disconnects, the file on disk must reflect the exact last completed file.
5. **Maintain task states:**
   - Completed
   - Current
   - Remaining
6. **Safe checkpoint if limits approach:**
   - Update progress.
   - Leave resumption instructions.

---

### SESSION START DIRECTIVE
**At the start of every session:**
1. Read `MULTIPLAYER_PROGRESS.md` first.
2. Check the `RESUME POINTER` block.
3. Review Graphify outputs if architecture context is required.
4. Immediately continue from the active `[DOING]` or next `[TODO]` task.

---

### LONG-RUNNING TASK PROTOCOL
Rules:
- Reuse existing Graphify outputs whenever possible.
- Do not rebuild Graphify unless necessary.
- Prefer small completed milestones.
- Update progress after every completed sub-task.
- Leave resumable checkpoints before context exhaustion.
- Preserve progress over completion speed.

Goal:
Never lose project progress due to session limits, context limits, runtime limits, or interrupted execution.

---

### KEY CODEBASE FINDINGS (FROM AUDIT)
- **140 game-authored scripts** in `Assets/Scripts/`
- **16+ Singleton classes** with `static Instance` + `DontDestroyOnLoad` (PlayerMovement, Inventory, TimeManager, SoilManager, etc.) — MUST REPLACE
- **Scene transitions** use `SceneManager.LoadScene` (full reload) + static `currentScene` — MUST USE ADDITIVE LOADING
- **Save schema:** `SaveData` { PlayerData, InventoryData, GameTimeData, FarmData, RanchData }
- **No Netcode packages installed yet** — Sprint 1 starts with package installation

---

### NETWORK ARCHITECTURE PRINCIPLES
| State Type | Ownership | Sync Method |
|------------|-----------|-------------|
| **Shared World** (Time, Crops, Trees, Rocks, Chests, Drops, Shops) | Server (Host) | `NetworkList` / `NetworkVariable` + `ServerRpc` validation |
| **Per-Player** (Movement, Inventory, Stamina, Money, Recipes, Hotbar) | Client (Owner) | Owner-Authoritative `NetworkTransform` + `NetworkVariable` for stats |
| **Visual Only** (Camera, UI, Minimap, Season sprites) | Per-Client | Local only, driven by synced world state |

---

### PACKAGE REQUIREMENTS (SPRINT 1)
Add to `Packages/manifest.json`:
- `com.unity.netcode.gameobjects` (NGO 2.x)
- `com.unity.services.multiplayer` (Relay, Lobby, Authentication)
- `com.unity.multiplayer.playmode` (MPPM for Play Solo / Host / Client in Editor)

---

### SPRINT ROADMAP SUMMARY
1. **Sprint 1:** Packages, Core Session (Solo/Relay Host/Join Code), Player Movement, Camera, Stamina, Money, InteractController, Minimap
2. **Sprint 2:** Per-Player Inventory, Hotbar, Chest (Anti-Race Lock), ShippingBin
3. **Sprint 3:** Server-Authoritative Farming (SoilManager, CropTile, Tree, Rock, ItemDropSpawner, WorldItem)
4. **Sprint 4:** TimeManager (Sleep Vote), ShopNPC (Seed Sync), CraftingTable, RanchManager, FishingController
5. **Sprint 5:** Multi-Area Interior Transitions (No Scene Reload), Host-Client Multi-Player SaveManager, Final Cleanup

---

### TEAM-BRANCH ANTI-CONFLICT & EDITOR-CONTROL RULES (SPRINT 2–5)

**Concurrent `main` Development Context:** `feature/multiplayer` is developed in parallel while teammates actively add Singleplayer features on `main`.

#### Rule A (Non-Destructive Bridge Pattern)
- **NEVER** delete, rename, or rewrite existing Singleplayer core classes (`SoilManager`, `Inventory`, `TimeManager`, `Chest`, `ShippingBin`, `RanchManager`, `FishingController`).
- Keep them intact so `main` merges cleanly.
- Place all new multiplayer logic in `Assets/Scripts/Networking/` (`*NetworkBridge.cs` / `*NetworkService.cs`).
- Inject minimal, clearly marked `// [MP-HOOK]` blocks (2–5 lines) inside existing scripts.

#### Rule B (Scene & Prefab Isolation)
- Avoid editing `Main.unity` or base prefabs directly when **Unity Prefab Variants** (`Player_Network.prefab`, `Chest_Network.prefab`, `WorldItem_Network.prefab`) or modular manager prefabs (`NetworkSystems.prefab`) can be used, preventing Unity YAML merge conflicts.

#### Rule C (Solo Mode Guarantee)
- Every Sprint milestone MUST keep `Play Solo` (`127.0.0.1` local host) **100% playable** so merging into `main` never blocks teammates.

#### Rule D (No Hidden Runtime UI / Scene Generation)
- **NEVER** generate UI panels, Buttons, TextMeshPro elements, or scene GameObjects dynamically via C# (`new GameObject(...)`) in production scripts.
- Always expose clean `[SerializeField] private` fields with `[Header]` and `[Tooltip]` attributes so the developer can design UI and wire Prefabs visually inside the Unity Editor.

#### Rule E (Mandatory File Modification Logging)
- Every task (`S2-*` through `S5-*`) MUST append its exact modified/created file paths, method names, and line ranges to the `FILE MODIFICATION LOG` table in `MULTIPLAYER_PROGRESS.md` before marking `[DONE]`.