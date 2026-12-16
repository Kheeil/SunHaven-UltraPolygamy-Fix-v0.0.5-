# Unofficial Fix & Enhanced Ultra Polygamy Mod (v0.0.6)

Recompiled, fixed, and expanded for the latest version of **Sun Haven** (BepInEx 5 x64).  
Original mod by **vurawnica**, previous updates by **wolfitdm / Werri**.

## Download
👉 **[Download the latest release (.zip) here](https://github.com/Kheeil/SunHaven-UltraPolygamy-Fix/releases/latest)**

*(Do not download `PolygamyPlugin.cs` alone — download the `.zip` file from the **Assets** section in Releases.)*

## Features (v0.0.6)
* **Bilingual Single DLL (EN / ES):** Automatically detects Sun Haven's active language (`Auto`), or lets you force English/Spanish in the config.
* **Automatic Daily Spouse Rotation:** Choose between `Manual`, `Sequential`, or `Random` daily rotation for who lives at home, with optional **Whitelist** and **Blacklist** filters.
* **Wedding Anniversaries:** Automatically records the season and day of each marriage. On your anniversary, you get a morning notification and that spouse is prioritized at home for the day.
* **All Spouses Act Married:** Optional toggle (enabled by default) so all of your spouses treat you as married in town (dialogues & gifts), not just the one currently living at home.
* **Immersive Marriage Bed Menu:** Natural dialogue options, plus a toggle to stay with your current spouse for one more day without resetting your rotation.
* **Morning Notifications & Status Hotkey:** Subtle in-game notifications on spouse rotation, rainy days, and anniversaries, plus an optional hotkey to check your married list anytime.
* **Ceremony Softlock Prevention:** Safely clears stuck marriage quests so subsequent weddings start cleanly.

## Configuration
All settings can be edited in `BepInEx/config/vurawnica.sunhaven.polygamy.cfg` or live in-game using **ModConfMenu** / **ConfigurationManager**.

## Installation
1. Install **BepInEx 5 (x64)** for Sun Haven.
2. Remove any previous version of `vurawnica.sunhaven.Polygamy.dll` from `Sun Haven/BepInEx/plugins/`.
3. Extract and drop the new `vurawnica.sunhaven.Polygamy.dll` into `Sun Haven/BepInEx/plugins/`.

## Credits
* Original mod: **vurawnica**
* Previous updates: **wolfitdm / Werri** ([SunHavenEx](https://github.com/wolfitdm/SunHavenEx/tree/main/Polygamy))
