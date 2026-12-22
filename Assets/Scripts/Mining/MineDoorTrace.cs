#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Screen = BlitzyUI.Screen;
using UIManager = BlitzyUI.UIManager;
using Debug = UnityEngine.Debug;

/// <summary>Records one Main mine doorway RMB and its resulting UI activity.</summary>
internal static class MineDoorTrace
{
    private const string Prefix = "MINE-DOOR";
    private const string RelativePath = "Logs/MineDoorTrace.txt";
    private const int MaxLines = 96;
    private const int MaxLineLength = 640;
    private const float CaptureSeconds = 6f;
    private const int MaxFrames = 720;
    private static readonly List<string> Lines = new(MaxLines);
    private static int clickFrame;
    private static string clickId;
    private static float endTime;
    private static bool capturing;
    private static bool dirty;
    private static bool capturePublished;
    private static int emitted;
    private static int controllerUpdates;
    private static int sampleFrame;
    private static Screen opened;
    private static Screen.Id openedId;
    private static bool fileErrorReported;

    internal static bool IsCapturing => capturing;
    internal static bool IsClickFrame => capturing && Time.frameCount == clickFrame;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Install()
    {
        capturing = dirty = fileErrorReported = false;
        opened = null;
        Lines.Clear();
        Application.logMessageReceived -= ObserveException;
        Application.logMessageReceived += ObserveException;
        Application.quitting -= Finish;
        Application.quitting += Finish;

        // Observe legacy input before gameplay Update and publish after the frame's UI work.
        // Keep the existing loop entries and their relative order.
        var loop = PlayerLoop.GetCurrentPlayerLoop();
        var systems = loop.subSystemList;
        for (int i = 0; i < systems.Length; i++)
        {
            bool beforeUpdate = systems[i].type == typeof(UnityEngine.PlayerLoop.Update);
            if (!beforeUpdate && systems[i].type != typeof(UnityEngine.PlayerLoop.PostLateUpdate)) continue;
            var entries = new List<PlayerLoopSystem>(systems[i].subSystemList);
            entries.RemoveAll(entry => entry.type == typeof(MineDoorTrace));
            entries.Insert(beforeUpdate ? 0 : entries.Count, new PlayerLoopSystem
            {
                type = typeof(MineDoorTrace),
                updateDelegate = beforeUpdate ? ObserveClick : EndFrame
            });
            systems[i].subSystemList = entries.ToArray();
        }
        PlayerLoop.SetPlayerLoop(loop);
    }

    private static void ObserveClick()
    {
        if (capturing || !Application.isPlaying) return;
        bool legacyRightDown = Input.GetMouseButtonDown(1);
        bool uiRightDown = Mouse.current?.rightButton.wasPressedThisFrame == true;
        if (!legacyRightDown && !uiRightDown) return;
        try
        {
            Vector3 pointer = legacyRightDown ? Input.mousePosition : (Vector3)Mouse.current.position.ReadValue();
            Camera camera = Camera.main;
            var avatar = PlayerNetworkAvatar.LocalInstance;
            var player = avatar != null ? avatar.transform : PlayerMovement.instance?.transform;
            foreach (var door in UnityEngine.Object.FindObjectsByType<MineEntrance>(FindObjectsSortMode.None))
            {
                if (door.gameObject.scene.name != "Main") continue;
                Vector3 position = door.transform.position;
                // Broad context filter only. The real physics query and distance gate are logged separately.
                Vector3 world = camera != null
                    ? camera.ScreenToWorldPoint(new Vector3(pointer.x, pointer.y,
                        camera.WorldToScreenPoint(position).z))
                    : position;
                bool nearPointer = camera != null && Vector2.Distance(world, position) <= 2.5f;
                bool nearPlayer = player != null && Vector2.Distance(player.position, position) <= 3.5f;
                if (!nearPointer && !nearPlayer) continue;

                Lines.Clear();
                fileErrorReported = capturePublished = false;
                emitted = controllerUpdates = 0;
                opened = null;
                openedId = null;
                sampleFrame = int.MaxValue;
                clickFrame = Time.frameCount;
                clickId = Guid.NewGuid().ToString("N").Substring(0, 8);
                endTime = Time.realtimeSinceStartup + CaptureSeconds;
                capturing = true;
                Record($"RMB utc={DateTime.UtcNow:O} legacyDown={legacyRightDown} inputSystemDown={uiRightDown} " +
                    $"pointer={pointer:F1} nearPointer={nearPointer} nearPlayer={nearPlayer}");

                var session = NetworkSessionService.Instance;
                var bridge = avatar != null ? avatar.InventoryNetworkBridge : null;
                var hotbar = bridge != null ? bridge.HotbarController : null;
                if (hotbar == null) hotbar = UnityEngine.Object.FindFirstObjectByType<HotbarController>();
                var inventory = bridge != null ? bridge.LocalInventory : Inventory.Instance;
                var slot = hotbar != null && inventory != null ? inventory.GetSlot(hotbar.SelectedSlotIndex) : null;
                Record($"RMB_CONTEXT scene={SceneManager.GetActiveScene().name} mode={session?.CurrentMode} " +
                    $"ready={session?.IsSessionReady} readyFrame={session?.ReadyFrame} owner={avatar?.IsOwner} " +
                    $"spawned={avatar?.IsSpawned} playerSlot={avatar?.SlotIndex} " +
                    $"ownerInteractActive={avatar?.InteractController?.isActiveAndEnabled} " +
                    $"hotbarIndex={hotbar?.SelectedSlotIndex} item={slot?.ItemData?.ItemID ?? "-"} " +
                    $"camera={(camera != null ? camera.name : "-")} " +
                    State());
                return;
            }
        }
        catch (Exception exception)
        {
            if (capturing) Record($"observeError={exception.GetType().Name}");
        }
    }

    internal static void ControllerUpdate(InteractController controller)
    {
        controllerUpdates++;
        var net = controller.GetComponentInParent<Unity.Netcode.NetworkObject>();
        Record($"INTERACT_UPDATE object={controller.name} spawned={net?.IsSpawned} " +
            $"owner={net?.IsOwner} networkObject={net?.NetworkObjectId}");
    }

    internal static string PointerTarget()
    {
        if (EventSystem.current?.currentInputModule is not InputSystemUIInputModule module || Mouse.current == null)
            return "unavailable";
        // Existing EventSystem result. Do not raycast or dispatch another pointer event.
        var target = module.GetLastRaycastResult(Mouse.current.deviceId).gameObject;
        if (target == null) return "-";
        var handler = ExecuteEvents.GetEventHandler<IPointerClickHandler>(target);
        return $"{target.name} clickHandler={handler?.name ?? "-"}";
    }

    internal static void Record(string message)
    {
        if (!capturing || Lines.Count >= MaxLines) return;
        if (Lines.Count == MaxLines - 1) message = "CAPTURE_LIMIT";
        message = message.Replace('\r', ' ').Replace('\n', ' ');
        if (message.Length > MaxLineLength) message = message.Substring(0, MaxLineLength);
        Lines.Add($"{Prefix} click={clickId} frame={Time.frameCount} +{Time.frameCount - clickFrame} {message}");
        dirty = true;
    }

    internal static string State() => UIManager.MineDoorTraceState();

    internal static string Caller()
    {
        // Keep only a short chain of method names, without argument values or source paths.
        var trace = new StackTrace(2, false);
        string caller = "";
        for (int i = 0, count = 0; i < trace.FrameCount && count < 3; i++)
        {
            var method = trace.GetFrame(i)?.GetMethod();
            if (method?.DeclaringType == null || method.DeclaringType == typeof(MineDoorTrace)) continue;
            if (count++ > 0) caller += ">";
            caller += $"{method.DeclaringType.Name}.{method.Name}";
        }
        return caller;
    }

    internal static void Open(Screen screen)
    {
        // Preserve the mine panel for later inspection even if another screen takes focus.
        if (openedId != BlitzyUI.ScreenIds.MineEntrance || screen.id == BlitzyUI.ScreenIds.MineEntrance)
        {
            opened = screen;
            openedId = screen.id;
            sampleFrame = Time.frameCount + 2;
        }
        Sample("OPEN", screen);
    }

    internal static void PushFinished(Screen screen)
    {
        if (screen == opened) sampleFrame = Time.frameCount + 2;
    }

    private static void Sample(string phase, Screen screen)
    {
        try
        {
            bool screenExists = screen != null;
            Record($"{phase} screen={(screenExists ? screen.id : null)} " +
                $"screenEnabled={screenExists && screen.isActiveAndEnabled} {State()}");
            if (!screenExists) return;
            var panel = screen.transform.Find("Panel") as RectTransform;
            DescribeRect("screen", screen.transform as RectTransform);
            if (panel != null) DescribeRect("panel", panel);

            for (Transform node = panel != null ? panel : screen.transform; node != null; node = node.parent)
            {
                Record($"HIERARCHY {node.name} self={node.gameObject.activeSelf} " +
                    $"active={node.gameObject.activeInHierarchy} sibling={node.GetSiblingIndex()}");
                foreach (CanvasGroup group in node.GetComponents<CanvasGroup>())
                    Record($"GROUP {node.name} enabled={group.enabled} alpha={group.alpha:F3} " +
                        $"ignoreParents={group.ignoreParentGroups} raycasts={group.blocksRaycasts}");
                if (node.TryGetComponent(out Canvas canvas))
                {
                    var camera = canvas.worldCamera;
                    Record($"CANVAS {node.name} active={canvas.isActiveAndEnabled} mode={canvas.renderMode} " +
                        $"override={canvas.overrideSorting} sorting={canvas.sortingLayerName}/{canvas.sortingOrder} " +
                        $"renderOrder={canvas.renderOrder} display={canvas.targetDisplay} rect={canvas.pixelRect} " +
                        $"camera={camera?.name ?? "-"} cameraActive={camera?.isActiveAndEnabled} " +
                        $"cameraRect={camera?.pixelRect} depth={camera?.depth} mask={camera?.cullingMask}");
                }
                if (node.TryGetComponent(out Animator animator))
                {
                    bool initialized = animator.isInitialized && animator.layerCount > 0;
                    var state = initialized ? animator.GetCurrentAnimatorStateInfo(0) : default;
                    Record($"ANIMATOR {node.name} enabled={animator.isActiveAndEnabled} initialized={initialized} " +
                        $"state={state.shortNameHash} time={state.normalizedTime:F2} " +
                        $"transition={initialized && animator.IsInTransition(0)} speed={animator.speed:F2}");
                }
                if (node.TryGetComponent(out Animation animation))
                    Record($"ANIMATION {node.name} enabled={animation.isActiveAndEnabled} playing={animation.isPlaying}");
            }
        }
        catch (Exception exception)
        {
            Record($"sampleError={exception.GetType().Name}");
        }
    }

    private static void DescribeRect(string label, RectTransform rect)
    {
        if (rect == null) return;
        var canvas = rect.GetComponentInParent<Canvas>(true);
        var root = canvas != null ? canvas.rootCanvas : null;
        var camera = root == null || root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;
        var viewport = camera != null ? camera.pixelRect : root != null ? root.pixelRect :
            new Rect(0f, 0f, UnityEngine.Screen.width, UnityEngine.Screen.height);
        var corners = new Vector3[4];
        rect.GetWorldCorners(corners);
        Vector2 min = RectTransformUtility.WorldToScreenPoint(camera, corners[0]);
        Vector2 max = min;
        foreach (Vector3 corner in corners)
        {
            Vector2 point = RectTransformUtility.WorldToScreenPoint(camera, corner);
            min = Vector2.Min(min, point);
            max = Vector2.Max(max, point);
        }
        var bounds = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        var graphic = rect.GetComponent<Graphic>();
        Record($"RECT {label} name={rect.name} local={rect.rect} scale={rect.lossyScale:F3} " +
            $"pixels={bounds} viewport={viewport} overlaps={bounds.Overlaps(viewport)} " +
            $"graphicActive={graphic?.isActiveAndEnabled} cull={graphic?.canvasRenderer.cull} " +
            $"graphicAlpha={graphic?.color.a} inheritedAlpha={graphic?.canvasRenderer.GetInheritedAlpha()}");
    }

    private static void ObserveException(string message, string stack, LogType type)
    {
        if (!capturing || type != LogType.Exception) return;
        foreach (string line in stack.Split('\n'))
        {
            if (!line.Contains("BlitzyUI.") && !line.Contains("MineEntrance") &&
                !line.Contains("InteractController") && !line.Contains("HotbarUI") &&
                !line.Contains("ExecuteEvents.")) continue;
            int arguments = line.IndexOf('(');
            int separator = message.IndexOf(':');
            string name = separator > 0 && separator <= 80 ? message.Substring(0, separator) : "Exception";
            Record($"EXCEPTION type={name} location={(arguments > 0 ? line.Substring(0, arguments).Trim() : "-")}");
            break;
        }
    }

    private static void EndFrame()
    {
        if (!capturing) return;
        try
        {
            if (IsClickFrame)
                Record($"RMB_END controllerUpdates={controllerUpdates} pointer={PointerTarget()} {State()}");
            if (Time.frameCount == sampleFrame)
                Sample($"AFTER_LAYOUT expected={openedId}", opened);

            bool complete = Time.realtimeSinceStartup >= endTime || Time.frameCount - clickFrame >= MaxFrames;
            if (complete)
            {
                Sample($"END expected={openedId?.ToString() ?? "-"}", opened);
                capturing = false;
            }
            Publish();
        }
        catch (Exception exception)
        {
            if (fileErrorReported) return;
            fileErrorReported = true;
            Debug.LogWarning($"{Prefix} click={clickId} frame={Time.frameCount} " +
                $"capture write/sample failed for {RelativePath}: {exception.GetType().Name}");
        }
    }

    private static void Finish()
    {
        if (!capturing) return;
        Record("PLAY_STOP");
        EndFrame();
        capturing = false;
    }

    private static void Publish()
    {
        if (!dirty) return;
        for (; emitted < Lines.Count; emitted++) Debug.Log(Lines[emitted]);
        WriteCapture(Path.Combine(Application.dataPath, "..", RelativePath), Lines, !capturePublished);
        capturePublished = true;
        dirty = false;
    }

    private static void WriteCapture(string path, IEnumerable<string> lines, bool preservePrevious)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string pending = path + ".tmp";
        File.WriteAllLines(pending, lines);
        if (File.Exists(path))
        {
            // Rotate only on the first successful write of a new click.
            string previous = preservePrevious ? Path.ChangeExtension(path, "previous.txt") : null;
            File.Replace(pending, path, previous);
        }
        else File.Move(pending, path);
    }
}
#endif
