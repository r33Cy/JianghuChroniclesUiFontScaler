# Jianghu Chronicles UI Font Scaler

A BepInEx 5 plugin for *Jianghu Chronicles* that fixes English UI text clipping, overlap, inline currency icon sizing, and bullet/star vertical alignment. Works with both the official English Localization Test and `XUnity.AutoTranslator`.

## Before & After

Captured with default `v1.2.0` settings (`ScaleFactor = 0.61`, `EnableBoundedBestFit = true`, `TabIndentVerticalShift = 0.95`).

### Diplomacy / Sect Table
| Before (Vanilla) | After (`v1.2.0`) |
| :---: | :---: |
| ![Diplomacy table before scaling](docs/images/diplomacy-before.png) | ![Diplomacy table after scaling](docs/images/diplomacy-after.png) |

### Weapon Tooltip (`TextPic` Currency & Affix Alignment)
| Before (Vanilla) | After (`v1.2.0`) |
| :---: | :---: |
| ![Weapon tooltip before scaling](docs/images/tooltip-before.png) | ![Weapon tooltip after scaling](docs/images/tooltip-after.png) |

### Player Combat Skill Callout Banner (`FixSplitSkillBanner`)
| Before (Vanilla) | After (`v1.3.0`) |
| :---: | :---: |
| ![Player skill callout banner before fix](docs/images/player-attack-before.png) | ![Player skill callout banner after fix](docs/images/player-attack-after.png) |

### Disciple Cards (`FixVanillaEnglishLayout`)
| Before (Vanilla English Layout) | After (`v1.5.0`) |
| :---: | :---: |
| ![Disciple cards before layout fix](docs/images/disciples-patch-off.png) | ![Disciple cards after layout fix](docs/images/disciples-patch-on.png) |

### Disciple Details (`FixVanillaEnglishLayout`)
| Before (Vanilla English Layout) | After (`v1.5.0`) |
| :---: | :---: |
| ![Disciple details before layout fix](docs/images/disciple-patch-off.png) | ![Disciple details after layout fix](docs/images/disciple-patch-on.png) |

### Ultrawide Construction Camera (`FixUltrawideConstructionCamera`)
| Before (Vanilla 21:9) | After (`v1.5.0`) |
| :---: | :---: |
| ![Construction view before ultrawide FOV fix](docs/images/construction-view.png) | ![Construction view after ultrawide FOV fix](docs/images/construction-view-patched.png) |

> *Note: Screenshots include translated strings via `XUnity.AutoTranslator` alongside the built-in English localisation test; this plugin handles UI scaling and alignment only and works with either setup.*

## Features

- **Global Proportional Font Scaling**: Automatically scales `UnityEngine.UI.Text` components containing visible Latin letters while leaving CJK-only text untouched.
- **Bounded BestFit**: Enables Unity `BestFit` capped strictly at the scaled font size so cramped boxes can shrink further without enlarging other labels.
- **Inline Icon Scaling (`TextPic`)**: Proportionally scales `TextPic` coin and ingot dimensions (`imageSize` and `imageOffset`) alongside `fontSize`.
- **Indent & Vertical Centring Compensation**: Expands leading full-width space indents (`\u3000`) during mesh generation so scaled text continues to clear sibling bullet/star icons, and applies a resolution-independent downward shift on top-aligned indented rows to keep Line 1 centred on its icon.
- **Player Skill Callout Banner Fix**: Routes the player character's combat skill callout through the single-box companion banner (`AIDZTextEffectUI`) so English skill names translate as a full phrase instead of splitting and overlapping per character (e.g. `"Yue Tooth Slash"` -> `"Crescent Slash"`).
- **Instant Dialogue Text (`InstantDialogueText`)**: Displays NPC interaction dialogue lines all at once instead of revealing them character by character, so `XUnity.AutoTranslator` translates immediately and holding Submit is no longer needed to speed up text reveal.
- **Vanilla English Layout Fix (`FixVanillaEnglishLayout`)**: Suppresses the game's overlapping English `RectTransform` overrides on Disciple Cards (`StudentDetailCellItemUI`) and Disciple Details (`StudentBaseInfoUI`), preserving left edges and aligning values neatly beside their labels.
- **Ultrawide Construction Camera Fix (`FixUltrawideConstructionCamera`)**: Prevents construction mode from shrinking vertical camera FOV below `10°` on ultrawide (`> 16:9`) monitors so the entire sect remains visible top-to-bottom.
- **Live Config Reload (`F8`)**: Reloads configuration from disk and reapplies scaling to all active UI text without restarting the game.

## Requirements

- **BepInEx 5.x** (Mono, x64) installed in your *Jianghu Chronicles* game directory.

## Installation

1. Download the latest release archive (`JianghuChroniclesUiFontScaler-v1.5.1.zip`).
2. Extract the contents directly into your *Jianghu Chronicles* game root folder so that `JianghuChroniclesUiFontScaler.dll` is placed in `BepInEx\plugins\`.
3. *(Optional)* If you also use `XUnity.AutoTranslator`, set `EnableUIResizing=False` in `AutoTranslatorConfig.ini` to avoid double-scaling UI text.

## Configuration

On first launch, a configuration file is generated at:
`BepInEx\config\com.r33cy.jianghuchronicles.uifontscaler.cfg`

| Key | Default | Description |
| --- | --- | --- |
| `Enabled` | `true` | Enable proportional UI font scaling for English/Latin text. |
| `ScaleFactor` | `0.61` | Multiplier applied to the original font size (e.g., `0.61` = 61%). |
| `MinFontSize` | `10` | Minimum scaled font size in pixels. |
| `EnableBoundedBestFit` | `true` | Enable Unity `BestFit` capped at the scaled font size. |
| `ScaleTextPicIcons` | `true` | Scale fixed `TextPic` inline icon dimensions (`imageSize`/`imageOffset`) proportionally. |
| `CompensateTabIndent` | `true` | Expand leading full-width space indents (`\u3000`) during mesh generation to clear sibling icons. |
| `TabIndentVerticalShift` | `0.95` | Downward shift as a fraction of font-size reduction (`0.0` = off) for top-aligned indented rows. |
| `FixSplitSkillBanner` | `true` | Route the player's combat skill callout through `AIDZTextEffectUI` so skill names translate as a full phrase instead of per-character. |
| `InstantDialogueText` | `true` | Display NPC interaction dialogue lines all at once instead of character by character so `XUnity.AutoTranslator` translates immediately. |
| `FixVanillaEnglishLayout` | `true` | Keep original prefab field positions on Disciple Cards and Disciple Details instead of the game's overlapping English layout overrides. |
| `FixUltrawideConstructionCamera` | `true` | Prevent construction mode from shrinking vertical camera FOV below `10°` on ultrawide (`> 16:9`) monitors. |
| `ReloadHotkey` | `F8` | Hotkey to reload config from disk and re-apply scaling to all active UI text. |

### Live Reload

Edit `com.r33cy.jianghuchronicles.uifontscaler.cfg` while the game is running, save the file, and press **`F8`** in-game to apply changes immediately.

## Building from Source

1. Copy `Local.props.example` to `Local.props` and set `<GameDir>` to your local *Jianghu Chronicles* installation path (or pass `-p:GameDir="..."` / set the `JHL_GAME_DIR` environment variable).
2. Build in Release mode:
   ```powershell
   dotnet build -c Release
   ```
3. Output DLL: `bin\Release\netstandard2.1\JianghuChroniclesUiFontScaler.dll`.

## Compatibility & Game Patches

This plugin hooks core Unity UGUI `Text` properties and `OnPopulateMesh` rather than game-specific UI scripts, making routine game patches low-risk. If a future update causes unexpected layout issues, you can disable scaling immediately by setting `Enabled = false` in the config and pressing `F8`.
