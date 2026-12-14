# Unofficial Fix for Ultra Polygamy Mod (v0.0.5)

Recompiled and fixed for the latest version of **Sun Haven** (BepInEx 5 x64).  
Original mod by **vurawnica**, updated by **wolfitdm / Werri**.

## Download
👉 **[Download the latest release (.zip) here](https://github.com/Kheeil/SunHaven-UltraPolygamy-Fix-v0.0.5-/releases/latest)**

*(Do not download `PolygamyPlugin.cs` alone — download the `.zip` file from the **Assets** section in Releases.)*

## What was fixed
* **Fixed crash on startup (`Awake`):** Fixed case-sensitive typo (`"OnChangescene"` → `"OnChangeScene"`) and added null checks before patching so Harmony loads reliably.
* **Fixed Love Letter & Wedding Ring patches:** Added missing `ref` to `__result`, fixed early return logic when proposals should be declined, and removed conflicting `Postfix` overrides so all dialogues properly use the game's native `ScriptLocalization` (works in any language).
* **Fixed Marriage Bed menu (`RequestSleep`):** Fixed `Prefix` returning `true` instead of `false`, which caused the vanilla sleep prompt to overlap the "Change main spouse" menu.
* **Added missing Elyssia & Thorian support** in `HandleMemoryLossPotion` and cleaned up null checks in divorce and spouse switching.

## Installation
1. Install **BepInEx 5 (x64)** for Sun Haven.
2. Remove any previous version of `vurawnica.sunhaven.Polygamy.dll` from `Sun Haven/BepInEx/plugins/`.
3. Extract and drop the new `vurawnica.sunhaven.Polygamy.dll` into `Sun Haven/BepInEx/plugins/`.

## Credits
* Original mod: **vurawnica**
* Previous updates: **wolfitdm / Werri** ([SunHavenEx](https://github.com/wolfitdm/SunHavenEx/tree/main/Polygamy))
