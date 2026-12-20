# Game cursor and tool hover setup

## Game cursor

1. Open `Assets/Scenes/Main.unity`. Select the root **NetworkSystems** object with `NetworkSessionService`, then add **Game Cursor Controller** from `Assets/Scripts/GameCursorController.cs`.
2. Import a transparent PNG using **Texture Type = Cursor**, **Read/Write Enabled**, **Generate Mip Maps = Off**, and **Compression = None**. Click **Apply**. Assign it to **Cursor Texture**. For a 32 × 32 crosshair with a center click point, set **Hotspot** to X = 16 and Y = 16. Use (0, 0) for a tip in the upper-left corner. [Unity Cursor.SetCursor documentation](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Cursor.SetCursor.html)
3. Start **Play Solo**. Confirm the cursor changes after the avatar spawns and clicks at the chosen hotspot. Disconnect, disable the component, or clear **Cursor Texture** to restore the default.

## Tool target hover

Use `Assets/Scripts/ToolTargetHighlighter.cs` in both scenes.

- **Main.unity** — Add **Tool Target Highlighter** to the **FarmInputController** object. Assign **Main Camera** to **Pointer Camera** and the same **Hotbar** reference shown on **Farm Input Controller**. Copy its **Tool Config Databases** list in order. The current list is `HoeConfigDatabase`, `AxeConfigDatabase`, `PickaxeConfigDatabase`, `SickleConfigDatabase`, `WateringCanConfigDatabase`. The current **Tree Mask** is **Tree** and the empty **Bush Mask** uses **Bush**.
- **Mine.unity** — Add **Tool Target Highlighter** to **MineSystem**, alongside **Mine Action Controller**. Assign the same **Hotbar Controller** reference. Leave **Pointer Camera** empty to use **Camera.main**. Keep **Mine Rock Mask = Rock**, **Max Mine Range = 1.85**, and **Click Snap Radius = 0.35** to match the mining controller. A pickaxe with a `MiningToolData` asset uses that asset's range.
- Save both scenes. The HDR **Highlight Tint** multiplies the visible resource sprite on this client. The existing soil and hoe feedback keeps its own setup.

## Play Mode checks

Run with a disposable save in Play Solo, then with a Host and remote Client. Take turns as the acting owner.

- Swing with no movement, then sleep and wake with no movement as a separate test. Then move, swing, release movement before the swing ends, and sleep/wake. Check owner position after each lock and after the intentional wake-up teleport. Confirm that held movement resumes after unlock and that the other peer sees interpolated movement. Repeat beside a wall and with the other avatar nearby.
- On the farm, hover a trunk and its canopy trigger with an axe, a rock with a pickaxe, and a bush, a withered crop, and a healthy crop with a sickle. Try the same hovered tile from one and two grid cells away. Switch to hoe, move over UI, open the inventory, and enter another area. Check that the local tint clears and that the other window never shows your hover.
- In the mine, check rock and ore hover with the Wood and Copper Pickaxes. Move just inside and outside the equipped profile's range, then hover slightly off the collider within and outside the 0.35 click snap radius. Verify the same rock is hit when clicked and that the tint clears on exit.
- Connect and disconnect in both windows to check independent cursor apply/reset.
