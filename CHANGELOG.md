# Changelog

**Version format:** `MAJOR.MINOR.PATCH.BUILD`

| Position  | Meaning                                            | Example / Usage                                                                                                                          |
| --------- | -------------------------------------------------- |------------------------------------------------------------------------------------------------------------------------------------------|
| **MAJOR** | Major version / breaking change in behavior        | `1.0.0.0` = First stable, feature-complete release for the planned scope.                                                                |
| **MINOR** | Big user-facing release / new feature line         | `0.1.0.0` = New features, UX overhauls, or major internal changes that affect users. Breaking changes will be called out with a warning. |
| **PATCH** | Smaller compatible improvements + bug fixes        | `0.0.1.0` = Small UX improvements and bug fixes. Existing settings shouldn't be affected.                                                |
| **BUILD** | Internal-only / no user-visible changes            | `0.0.0.1` = Code cleanup, refactors, tests without functional changes.                                                                   |

Notes:
- Versions below `1.0.0.0` are pre-release.
- If a release resets settings or requires manual steps, it will be explicitly highlighted.

---

## v1.15.1.0 - Patch Preview

### Bug Fixes

- **Smart Dial default background**: use Smart Key's black default for all touch panels when no background color is configured.

---

## v1.15.2.0 - Patch Preview

### Bug Fixes

- **Dial touch display spacing**: add a divider between adjacent dials to match the spacing between panels within each dial.

---

## v1.15.0.0 - Feature Preview

### Features / Improvements

- **Smart Dial**: add a Stream Deck+ dial with three independent Smart Key panels; panel taps, matching encoder turns and dial presses run the active panel's actions.

---

## v1.14.14.0 - Patch Release

### Bug Fixes

- **Settings Dial panel sizing and backgrounds**: size text from the current values of settings the dial can cycle through, and use the Smart Key black background for the default left and right panels.

## v1.14.13.0 - Patch Release

### Bug Fixes

- **Settings Dial font consistency**: use one centered touch-display font size, sized for the tightest text across all panels and settings.

### Features / Improvements

- **Independent Settings Dial panel styles**: choose a shared format template for each panel's text and background colors; unset colors inherit the active rule.

## v1.14.12.0 - Patch Release

### Bug Fixes

- **Settings Dial centering**: render each left, center and right touch-display panel as one centered cell, with multiline text auto-fitted like Smart Key.

## v1.14.11.0 - Patch Release

### Bug Fixes

- **Settings Dial format templates**: apply the active rule's shared text and background colors to each touch-display panel, with centered text.

## v1.14.10.0 - Patch Release

### Bug Fixes

- **Settings Dial feedback**: render template lines in separate touch-strip rows so setting values and turn effects remain visible; show **Settings** on the dial key face.

## v1.14.9.0 - Patch Release

### Bug Fixes

- **Settings Dial templates reach the touch display**: initialize the template feedback from the evaluator before the dial's first render. The Stream Deck action descriptor is simply **Settings**.

---

## v1.14.8.0 - Patch Release

### Features / Improvements

- **Settings Dial box templates**: customize the left-turn, selected-setting/value, and right-turn text independently in the dial's Property Inspector. Templates support setting tokens and line breaks.

---

## v1.14.7.0 - Patch Release

### Features / Improvements

- **Settings Dial display**: the touch display is split into left, center and right panels, showing what each turn does and the selected setting's current value.

---

## v1.14.6.0 - Patch Release

### Features / Improvements

- **Settings Dial**: use a Stream Deck+ dial to cycle through live settings with a press and adjust the selected setting by rotating left or right. The touch display shows the setting text; existing Setting keys remain available.

---

## v1.14.5.0 - Patch Release

### Features / Improvements

- **Trigger game actions through telemetry**: telemetry keys can now send a Star Citizen action through the local telemetry API instead of simulating a keyboard press. The action picker reflects the actions currently available in game, and holdable actions can be held for a configured duration. Keyboard press remains the default.

---

## v1.14.4.0 - Patch Release

### Features / Improvements

- **Telemetry passphrase support**: configure the passphrase in **Control Panel > Telemetry Connection** for game builds that require it. The plugin sends it using the telemetry API's Bearer authorization header and pauses retries after an authentication rejection until the passphrase changes.

---

## v1.14.3.0 - Patch Release

### Features / Improvements

- **Rules can test the last value set on vJoy**: the attribute list of conditions (Smart Key rules and Config key template group rules) has a new **vJoy** group with the axes (0-100 %) and buttons of the configured vJoy devices. The values are the ones the plugin last set; keys and template group rules react right after each vJoy change.

---

## v1.14.2.0 - Patch Release

### Features / Improvements

- **Automatic actions on the `Distance` key**: the Off, Running and Alert looks each have a new **On activate** list of actions (Star Citizen actions, flags, vJoy, Open URL) that run once whenever the key switches to that look, without a key press.

---

## v1.14.1.0 - Patch Release

### Features / Improvements

- **Several distances on the `Distance` key**: the new optional **Target (km)** field sets the target distance of a single key. Keys with different targets count independently; an empty field keeps using the **DIST** setting.

---

## v1.14.0.0 - Minor Release

### Breaking Changes

- **`Adaptive Key`, `Toggle Key` and `Telemetry Display` are removed**, as announced in v1.13.0.0. Keys of these types that are already placed stop working; replace them with a `Smart Key`: a key without conditions and with one press action behaves like an `Adaptive Key`, and rules replace the state of a `Toggle Key` and the single attribute of a `Telemetry Display`.
- **The `Deprecated keys` section of the `Config` key is removed**, as there are no deprecated keys left.

### Features / Improvements

- **A template can be applied to the `Config` key**: its new **This key** section takes a text and a format template, and the key is drawn with the template's colors, image and flash.

---

---

## v1.13.3.0 - Patch Release

### Bug Fixes

- **Smart Key holds several actions**: when all press actions of a rule are Star Citizen actions without a delay, they are now pressed together and held until you release the key (before, only a single action was held and several were short taps).
- **Smart Key without an attribute runs its press actions**: a Smart Key that reads no attribute (no primary attribute and no conditions except on flags) no longer waits for telemetry data, so its Star Citizen press actions run.

---

## v1.13.2.0 - Patch Release

### Features / Improvements

- **Lower memory use**: images on the telemetry keys are now stored at the size of a key instead of their full resolution, reading `Data.p4k` creates far less temporary memory, and the memory used while the plugin starts is released afterwards. The garbage collector is also set to give memory back sooner.
- **Memory snapshots in the plugin log**: the log now has a short line with the process memory, the .NET heap and the collection counts at startup, when `Data.p4k` is opened and closed, and after initialization. A further line is only written, at most every 10 minutes, when the memory changed by 50 MB or more. This makes it possible to see where memory goes if it stays high.

---

## v1.13.1.0 - Patch Release

### Features / Improvements

- **More detail in the plugin log for vJoy and Smart Key presses**: each vJoy action now logs when it runs, when a device is acquired and what was set. A key press logs how many press actions the active rule has, and a press that is ignored or on a disabled key is logged as well. This makes it possible to tell why a press did nothing.

---

## v1.13.0.0 - Minor Release

### Changes

- **`Advanced Telemetry Display` is now `Smart Key`**: it is the one configurable key, with rules that combine conditions on attributes and flags and set the look and the press actions. Keys already placed keep working and only show the new name.
- **`Adaptive Key`, `Toggle Key` and `Telemetry Display` are deprecated** and will be removed in a future version. Use a `Smart Key` instead: a key without conditions and with one press action behaves like an `Adaptive Key`, and rules replace the state of a `Toggle Key` and the single attribute of a `Telemetry Display`. Existing keys keep working for now.

### Features / Improvements

- **Deprecated keys list on the `Config` key**: a new **Deprecated keys** section lists the keys of a deprecated type that are loaded, with their type, position (row and column) and selected function, so you can find and replace them. Stream Deck only loads the keys on the visible page of the current profile, so only those appear.

---

## v1.12.3.0 - Patch Release

### Changes

- **Deceleration rules test the original estimate**: with **Divide by** set, rules now compare the estimate in the attribute's own unit (for example meters) instead of the divided number; only the displayed text is divided. A rule written for kilometers, such as `< 2`, needs the value in meters (`< 2000`). The **Abbreviate** option and Decimals never affected rules.

---

## v1.12.2.0 - Patch Release

### Features / Improvements

- **Abbreviate option** on `Telemetry Display` and `Advanced Telemetry Display`: shortens numbers from 1,000 on with `k`, `m` and `b` (100,000 becomes `100k`, 100,000,000 becomes `100m`). Decimals then limits the decimals of the shortened number.

---

## v1.12.1.0 - Patch Release

### Features / Improvements

- **UEC setting on the Setting keys**: `Setting Select` can now select **UEC**, which shows the UEC earned or lost this session; `Setting Decrease` and `Setting Increase` (**RESET**) restart the count.

### Changes

- The **Reset UEC count** button of v1.12.0.0 in the `Config` key's Property Inspector was removed; use the UEC setting or the `Reset UEC count` press action instead.

---

## v1.12.0.0 - Minor Release

### Features / Improvements

- **UEC tracking moved into `Advanced Telemetry Display`**: a rule's text can use `{uec_balance}` and `{uec_change}` (abbreviated like before: `1.5k`, `1.25m`, `(12k)` for a loss; a line with `{uec_change}` is green for a gain and red for a loss). Rules can test the new attribute `Calculated › UEC change this session` (also printable as `{value:calculated.uec_change}`).
- **Reset UEC count press action**: a new action type in the Press list of a rule restarts the count from the current balance (works without telemetry).
- **Reset from the Config key**: the `Config` key's Property Inspector has a new **Reset UEC count** button.

### Breaking Changes

- **The UEC Tracker key was removed**: use `Advanced Telemetry Display` with the text `{uec_balance}\n{uec_change}` instead, and a `Reset UEC count` press action to replace pressing the key. Existing `UEC Tracker` keys have to be replaced.

---

## v1.11.1.0 - Patch Release

### Bug Fixes

- **"Add rules" shown on a key with a default setup**: an `Advanced Telemetry Display` key without rules showed "Add rules" even when its default rule had text (or an image, colors, template, sound, flags or press actions). Rules are optional: the placeholder now only appears while the default rule is empty too.

---

## v1.11.0.0 - Minor Release

### Features / Improvements

- **Open URL press action**: on `Advanced Telemetry Display` (and the other keys with a Press list) a press action can now open a web page in your browser (a new tab when a window is already open). The address can contain `{ship}`, `{class}` and `{manufacturer}`; they are empty when you are not in a ship, so the action also works outside of a ship (and without telemetry). Only `http` / `https` addresses are opened.

### Breaking Changes

- **The Web Link key was removed**: use an `Open URL` action on `Advanced Telemetry Display` instead. Existing `Web Link` keys have to be replaced; to keep the old behavior, give the rule a condition on the ship's name.

---

## v1.10.3.0 - Patch Release

### Features / Improvements

- **Larger text for 1-2 characters**: key text of one or two characters (for example `+`, `-`, `<` or `>`) is now drawn much larger so it is clearly visible. Longer text is sized as before.

---

## v1.10.2.0 - Patch Release

### Bug Fixes

- **vJoy not always working after startup**: if vJoy was not installed or ready yet when the plugin started, vJoy actions stayed broken until the plugin was restarted. The vJoy driver is now looked up again on every vJoy action, and a device that was lost (vJoy restarted or reconfigured, or taken by another application) is acquired again automatically.

---

## v1.10.1.0 - Patch Release

### Features / Improvements

- **Template group rules fallback**: the **Template group rules** section of the `Config` key has a new optional **Fallback** group (or `Default (main templates)`). With a fallback the rules decide completely: the matching rule's group, or the fallback group while no rule matches, is kept active and a manual switch with the **GROUP** setting is undone. Without one (the default) nothing changes: the active group stays as it is while no rule matches and the **GROUP** setting keeps working.

---

## v1.10.0.0 - Minor Release

### Features / Improvements

- **Template group rules**: on the `Config` key, a new **Template group rules** section lets rules activate a template group by themselves. Each rule has conditions like an `Advanced Telemetry Display` rule (any attribute or flag) and a group to activate; the first matching rule wins and its group is activated when that rule becomes the matching one, so the **GROUP** setting still works for manual switching. The rules run in the background, also when the `Config` key is not on a visible page.

---

## v1.9.1.0 - Patch Release

### Features / Improvements

- **Text search in rules**: rules and conditions on text attributes can now test `contains` / `does not contain`, a case-insensitive search for the value anywhere in the text (like `*value*`), next to `is` / `is not`.

---

## v1.9.0.0 - Minor Release

### Features / Improvements

- **vJoy actions**: the **Press** list of the telemetry keys gets a third action type, `vJoy`, next to `Star Citizen action` and `Flag`. It sets or nudges an axis of a [vJoy](https://github.com/BrunnerInnovation/vJoy) virtual joystick, or pulses, holds, toggles or sets a button. Requires the vJoy driver (Brunner Innovation build); see the usage guide.

---

## v1.8.0.0 - Minor Release

### Features / Improvements

- **Template groups**: on the `Config` key you can now create groups of format templates (for example one color scheme per scenario such as combat or mining, per ship or manufacturer, or a brighter and a darker set). While a group is active, every rule whose template has the same name as a template of the group uses the group's look, so existing keys change without being edited. Switch groups with the new **GROUP** setting of `Setting Select` (`Setting Decrease` / `Setting Increase` pick the previous / next group); the active group is remembered across restarts.

---

## v1.7.9.0 - Patch Release

### Features / Improvements

- Switching profiles is quicker: the connection to Star Citizen's telemetry stays open for 10 seconds after the last telemetry key goes away, so keys of the next profile show the current values right away instead of waiting for a reconnect.
- Telemetry keys no longer each ask Stream Deck for the shared format templates and flags when they load; only the first ones after the plugin starts do.

---

## v1.7.8.0 - Patch Release

### Features / Improvements

- Fixed the plugin not starting after an install or update. Stream Deck stops a plugin that takes longer than about 30 seconds to start, and the first start after an update rebuilds the keybindings from the game files, which could take that long. The plugin now connects to Stream Deck first and loads the keybindings in the background.

---

## v1.7.7.0 - Patch Release

### Features / Improvements

- Switching to a profile with many telemetry keys is faster. Every key used to rewrite the backup copy of the format templates and flags when it loaded, even when nothing had changed; the copy is now only written when the lists change.

---

## v1.7.6.0 - Patch Release

### Features / Improvements

- Buttons now appear much faster when Stream Deck starts and when you switch profiles. Each key used to build the full function list for the Property Inspector while loading, even with no Property Inspector open; it is now only built while the Property Inspector is open.

---

## v1.7.5.0 - Patch Release

### Features / Improvements

- Fixed the `Setting Select` key of the **DECEL** setting always showing `0 RUNS`; it now shows the runs recorded for your ship.

---

## v1.7.4.0 - Patch Release

### Features / Improvements

- The `Setting Select` key of the **DECEL** setting now shows the number of recorded runs for the ship you are flying and its master mode on its second line (`3 RUNS`).
- The **Distance** key shows kilometers with one decimal (`10.0 km`) instead of two.

---

## v1.7.3.0 - Patch Release

### Features / Improvements

- The **Alert** look of the `Distance` key now stays until your speed drops below 100 m/s, the target distance is reached or the maximum time has passed, whichever comes first. The **Alert (s)** field is replaced by **Max alert (s)** (default 30 s instead of 5 s); a value saved before keeps its number but now is the maximum.

---

## v1.7.2.0 - Patch Release

### Features / Improvements

- The **Distance** key now alerts **0.5 seconds earlier** than the exact braking point, the distance you cover at your current speed in that time, so you have time to react.

---

## v1.7.1.0 - Patch Release

### Features / Improvements

- The `Setting Select` key of a set now has a checkbox for the **DIST** setting, so it can be included in or left out of the cycle like the others.
- The `Setting Select` key of the **DECEL** setting shows only its name; the `CLEAR` and `REC` actions are already shown on the `Setting Decrease` and `Setting Increase` keys.

---

## v1.7.0.0 - Minor Release

### Features / Improvements

- The new **Distance** key alerts when you have to start braking to stop at a target distance. Pressing it counts the distance travelled (like the `Travel` key) and, using the recorded deceleration of your ship, switches from its **Running** look to its **Alert** look at the moment braking has to start; after the alert time set on the key (default 5 s) it goes back to **Off**, the default look. The target distance is the new **DIST** setting (5 to 100 km in steps of 5 km, default 10 km). Texts are configurable per look like on the other keys.
- The new **Web Link** key opens a web page in your browser (a new tab when a window is already open). Its address and its texts can contain `{ship}`, `{class}` and `{manufacturer}` of the ship you are flying; it has an **Available** look (a ship is reported) and a **Default** look, and only opens `http` / `https` addresses.
- You can now have **any number of sets of Setting keys**. Give the keys of a set the same name in the new **Set** field; every set has its own selection, and the `Setting Select` key of a set can limit the settings it cycles through with checkboxes. The setting values stay global, and the setting each set has selected is saved, so it is the same after a restart.
- The **Estimate** option of the `Deceleration` key is removed: ship speed always uses the recorded runs, the live rate remains for other attributes. The new **DECEL** setting on the **Setting keys** manages the recorded runs while flying: `Setting Decrease` (**CLEAR**) removes the recorded runs of the ship you are flying (every master mode) and `Setting Increase` (**REC**) starts recording a run, like pressing the `Deceleration` key.

> **Note:** a `Deceleration` key that was set to **Live rate** for ship speed now uses the recorded runs.

---

## v1.6.2.0 - Patch Release

### Features / Improvements

- The **O-SPD** (over speed) setting now changes in steps of 50 m/s instead of 10 m/s, from 50 to 1000 m/s (default 200 m/s). A value saved below 50 m/s is raised to 50 m/s.

---

## v1.6.1.0 - Patch Release

### Features / Improvements

- The **Setting keys** are simpler: one cut-off per type instead of two. The settings are now **RADAR** (the radar altitude cut-off, 1 to 20 s, default 10 s), **H-FUEL** and **Q-FUEL** (the hydrogen and quantum fuel level, default 25%), the new **O-SPD** (over speed, default 200 m/s) and **D-SPD** (upper speed of drifting, default 3 m/s) and **SOUNDS** (ON / OFF), with names of at most 6 characters. `Setting Decrease` and `Setting Increase` now only show the change (`-1 s`, `+5%`, `ON`, `OFF`); the value is shown on `Setting Select`.
- The calculated cut-offs are switches with three values like flags: **On**, **Off** and **Unavailable** (the game does not send what they need, for example no speed when not in a ship). New: `Over speed` (On at or above the O-SPD speed) and `Drift` (On between 0.1 m/s and the D-SPD speed), `Radar cut-off` (On while descending and the ground is reached within the RADAR seconds), and `Hydrogen fuel low` / `Quantum fuel low` replace the fuel status attributes. `Vertical distance at cut-off (m)` and `Radar altitude at cut-off (m)` replace the close / far pairs. Rules that still use the former `... in 5 s` / `... in 10 s` or `... at close / far cut-off` attributes keep working and follow the single cut-off.

> **Note:** the values you set with the Setting keys in 1.6.0.0 are not carried over; the new settings start at their defaults. Rules on the former fuel status (`Warning` / `Critical` / `Low`) need to be changed to `Hydrogen fuel low` / `Quantum fuel low` is `On`.

---

## v1.6.0.0 - Minor Release

### Features / Improvements

- New **Setting keys** to change values while flying: `Setting Select` shows the selected setting and its value (press it to select the next one), `Setting Decrease` and `Setting Increase` lower / raise it by one step. The settings are the **radar altitude cut-offs** `Radar close` (default 5 s) and `Radar far` (default 10 s), the **fuel warning and critical levels** for hydrogen and quantum fuel (defaults 50% and 25%, steps of 5%) and **Sounds** (On / Off) to switch the sounds of rules. They are saved and shared by all keys. Rules, images, colors, flash, sounds and format templates work as on the other telemetry keys, and rules can test the settings.
- New calculated attributes `Hydrogen fuel (%)`, `Quantum fuel (%)`, `Hydrogen fuel status` and `Quantum fuel status` (OK / Warning / Critical, from the fuel levels above) for a two-step fuel alarm.
- The calculated attributes use these cut-offs instead of the fixed 5 s and 10 s: they are now `Vertical distance at close cut-off (m)`, `Vertical distance at far cut-off (m)`, `Radar altitude at close cut-off (m)` and `Radar altitude at far cut-off (m)`. Rules that still use the former `... in 5 s` / `... in 10 s` attributes keep working and follow the close / far cut-off.

---

## v1.5.4.0 - Patch Release

### Features / Improvements

- Rule sounds have a new **No replay** option (ms): the sound is not played again until that many milliseconds after it last played, even if the rule becomes active again. Empty = always play, as before.

---

## v1.5.3.0 - Patch Release

### Features / Improvements

- New **calculated attributes** for rules on all telemetry keys: `Vertical distance in 5 s (m)` and `Vertical distance in 10 s (m)` (the vertical speed times 5 and 10 seconds; negative when descending), and `Radar altitude in 5 s (m)` and `Radar altitude in 10 s (m)` (the radar altitude plus that distance; 0 or less means a crash by then at the current vertical speed). Use them to warn of a likely crash into a planet.

---

## v1.5.2.0 - Patch Release

### Features / Improvements

- The `Travel Timer` and `Travel Display` keys are now **one `Travel` key** that works like the `Deceleration` key: it shows the result and reacts to being pressed. It has the looks **Start** (no measurement yet; pressing starts one), **Running** (elapsed minutes and distance; pressing stops it), **Stopped** (the frozen values; pressing starts a new measurement) and the **Unavailable** rules, each with text, image, sound, format template, colors, flash and press actions.

> **Warning:** `Travel Display` keys already placed are no longer available; replace them with the `Travel` key. On existing `Travel Timer` keys (now `Travel`) the Start look is kept, but the old Stop look is gone: set the new **Running** and **Stopped** looks.

---

## v1.5.1.0 - Patch Release

### Features / Improvements

- `Deceleration` key: the recording states **Armed**, **Recording**, **Saved** and **Discarded** each have their own look in the Property Inspector (text, image, sound, format template, colors, flash and flags to set). The text can use `{state}`, `{speed}`, `{runs}` and `{reason}`. Pressing the key during these states still runs the press action of the rule that would otherwise apply.

---

## v1.5.0.0 - Minor Release

### Features / Improvements

- `Deceleration` key: for the ship's speed it now **learns how your ship slows down** and shows the distance and time it would need to stop if you released the throttle now, taking the atmospheric density into account. Press the key, then release the throttle and let the ship stop to record a run; runs are kept per ship and master mode (SCM / NAV) in `%APPDATA%\SCStreamDeck\deceleration-profiles.json`, and newer runs weigh more. A leading `~` marks an estimate beyond the recorded speeds or densities. Without a recorded run the key shows `—`. The new **Estimate** option switches back to the previous live-rate extrapolation (`Live rate`), which is still used for attributes other than speed.

---

## v1.4.0.0 - Minor Release

### Features / Improvements

- New `Config` key: its Property Inspector is where the settings shared by the telemetry keys are created. All **format template** creation, editing and deletion moved there; the telemetry keys now only pick a template per rule. Existing templates are kept.
- **Flags**: create named on/off switches on the `Config` key (with a starting value; values return to it when the plugin restarts). Rule conditions can test them (`Flags › <name>`), a rule can switch flags once when it becomes active (**Sets flags**), and the press actions of `Advanced Telemetry Display` rules can set a flag on, off or toggle it (also without telemetry). Use them for example as a master warning or a "preflight check done" switch. A copy of the flags is kept in `%APPDATA%\SCStreamDeck\telemetry-flags.json` and restored like the templates.

---

## v1.3.0.2 - Minor Release

### Features / Improvements

- `Travel Display` key: like the Travel Timer it now has one **Display** look and an **Unavailable** list of rules instead of rules and a default look. While an Unavailable rule matches, the key shows that rule's look and does nothing when pressed. The look has text, image, colors, format template, flash, sound and press actions. Rules saved on the key before this version are read as Unavailable rules, so remove them.

---

## v1.3.0.1 - Minor Release

### Features / Improvements

- `Travel Timer` key: instead of rules and a default look it now has three looks, **Start**, **Stop** and **Unavailable**, each with text, image, colors, format template, flash and sound (Start and Stop also have press actions). The Unavailable rules (conditions on any attribute) decide when the key is unavailable: it then shows the matching rule's look and does nothing when pressed. Rules saved on the key before this version are read as Unavailable rules, so remove them.
- Telemetry keys run the press actions of the rule that was active when the key was pressed, even if the press changes the rule (this also applies to the `UEC Tracker` reset).

---

## v1.3.0.0 - Minor Release

### Features / Improvements

- New `Travel Timer` key: press to start measuring, press again to stop (the values freeze), press once more to reset and start a new measurement. Rules, images, flash, sounds and format templates work as on the other telemetry keys and can test the state.
- New `Travel Display` key: shows the elapsed time in minutes and tenths of a minute and the estimated distance travelled, in meters and in kilometers from 1 km. The distance integrates the ship's speed over time (trapezoid rule) while the measurement runs, also when the keys are not on the visible page.

---

## v1.2.0.2 - Minor Release

### Features / Improvements

- `UEC Tracker` key: the balance and the session change are abbreviated so the text fits the key at a bigger font size: `1.5k` from 1,000 (up to one decimal), `1.25m` from 1,000,000 and `1.25b` from 1,000,000,000 (up to two decimals). Losses stay in brackets, for example `(12k)`.

---

## v1.2.0.1 - Minor Release

### Features / Improvements

- New `UEC Tracker` key: shows your in-game UEC balance with the amount earned (green) or lost (red, in brackets) since the session started on a second line. Press the key to restart the count. Rules and format templates work as on the other telemetry keys.

---

## v1.2.0.0 - Minor Release

### Features / Improvements

- Format templates are also copied to `%APPDATA%\SCStreamDeck\telemetry-format-templates.json` and restored when Stream Deck loses the plugin's global settings, for example after installing the plugin again.
- New `Telemetry Debug` key: toggles a capture of the raw telemetry stream to `telemetry-debug.log` next to the plugin log, with field numbers, names from the protocol, unknown or mismatching fields flagged, the fields the game did not send, and a summary of attributes never sent. Use it when an attribute does not show up.
- Flashing rules and templates have a new **Flashes** option: **Text** (default; only the text blinks), **Background + image** (the text stays while the background and image blink to black) or **Everything**. Rules that flashed before now blink only the text; image and background stay.
- New format templates for the telemetry keys: a named bundle of text color, background color, image and flash interval that rules can use, shared by all telemetry keys.
- New `Deceleration` key: estimates the cumulative units (for ship speed: meters) and the time until a numeric attribute reaches zero from its reduction over a configurable window, with rounding and rule-based looks.
- The `Telemetry Display` keys read the available attributes from the installed game (`StarCitizen.exe`) instead of a built-in list, so they always match the game version; the built-in list remains as a fallback. The protocol that was read is exported next to the plugin log (`telemetry-protocol.proto` / `.desc`).
- New `Advanced Telemetry Display` key: rules combine conditions on several attributes (all / any), for example "landed AND hydrogen fuel low", texts can print any attribute with `{value:attribute.path}`, and each rule can run several press actions in order (with optional delays), which allows one key to act as a state-dependent toggle.
- New `Telemetry Display` key: shows any value from Star Citizen's local gRPC telemetry API and changes text, image and colors through ordered rules; each rule can optionally flash its text/image, play a sound when it becomes active and run a keybinding when the key is pressed.

---

## v1.1.3.0 - Patch Release

### Features / Improvements

- Bindings that use mwheel_up/mwheel_down will be retriggered while key is held down.

### Bug Fixes

- Fixed an Issue where some modifier keys didn't properly execute when combined with a mouse button.
- Fixed an Issue where `Hold` ActivationModes triggered multiple times when a binding had a modifier key

## v1.1.2.0 - Minor Release

### Features / Improvements

- Added `ActionMapsWatcherService` to monitor changes in `actionmaps.xml` and auto-sync keybindings in Stream Deck profiles when changes are detected (e.g., after in-game rebinding).
- Toggle Key now only shows Actions that are considered to be a `Toggle` based on their metadata, improving usability and reducing confusion.

### Bug Fixes

- Fixed an issue where actions with the same name/binding but different category/map would not be parsed correctly, which could lead to one action incorrectly shown as `Unbound`.
- Fixed an issue where Toggle Key would not maintain its state when switching between different pages on the Stream Deck, leading to inconsistent behavior. Now only resets the state when the user explicitly triggers the reset, or the application restarts.
- Fixed an issue where some action bindings would not get parsed and show up as `Unbound` (e.g., `focus_on_chat_textinput` with `return` key).

### Documentation

- Added a note about mouse button bindings not working when moving the mouse. This is a Star Citizen (EAC) limitation which i can't do anything about.

### Internal / Refactor

- Introduced a keybindings JSON schema version to force-refresh cached keybindings when the data format changes.

## v1.0.2.0 - Patch Release
> [!NOTE]
> This update introduces a stable v2 identifier format for saved function bindings (v2|<actionName>|<mapName>).
> Existing Stream Deck profiles using the legacy format remain supported and will auto-migrate when the key becomes active/visible.

### Bug Fixes

- Fixed an issue where some keybindings would not get parsed correctly if it just contained a modifier (e.g. `Left Ctrl`), 
  or didn't have a UICategory assigned. 

## v1.0.1.0 - Patch Release

### Bug Fixes

- Fixed an issue where Data.p4k was not closed properly after reading, which could lead to file locks (e.g. when verifying game files in the launcher).

## v1.0.0.0 - Major Release
> [!NOTE]
> No breaking changes from v0.3.0.0. This is the first stable, feature-complete release for the planned scope.

### Features / Improvements

- Added `Toggle Key` to switch between two states, with an optional reset if the state gets out of sync
- Removed unbound functions category from the function dropdown
- Added a warning indicator for functions that have no keybinding
- Improved `Force Redetection` to re-scan `actionmaps.xml` from auto-detected installs and custom install paths, then refresh cached data

### Bug Fixes

- Various minor bug fixes and improvements

### Documentation

- Updated documentation to reflect new features and changes
- Added a legal note and “Made by the Community” badge to the docs site
- Minor spelling/grammar fixes across the docs

### Internal / Refactor

- Reduced technical debt (code cleanup + improved comments)

## v0.3.0.0 - Minor Release

### Features / Improvements

- Added a new `Control Panel` key along with a redesigned Property Inspector UI/UX
- Added theme switching support and a shared base CSS stylesheet so users can create custom themes
- Added the `Default` and `Crusader Blue` themes
- Added channel switching support to the `Control Panel` key
- Improved `Control Panel` UI/UX for channel overrides and state management (clearer loading/success/error states)
- Improved keybinding processing and action mapping (better label disambiguation and metadata usage)
- Improved installation detection UX/messaging
- Removed the `custom-paths.ini` workaround (custom paths are now managed via the `Control Panel` key)

### Bug Fixes

- None explicitly called out for this release (mostly new functionality plus stability/UX improvements)

### Internal / Refactor

- Major refactor/cleanup across keybinding services (executor/parser wiring simplifications; removed unused deps; some helpers moved to static)
- Reduced risk hotspots and improved maintainability by extracting logic into focused helpers/services
- Expanded and reorganized unit tests significantly (keybinding parsing/execution, activation modes, installation/state, localization, data parsing)
- Reduced reliance on `[ExcludeFromCodeCoverage]` by covering previously excluded logic with tests
- SonarQube/Rider-driven cleanup: reduced cognitive complexity, standardized formatting, removed dead code, tightened access modifiers
- DI/service initialization cleanup and consolidation

## v0.2.2.1

### Features / Improvements

- (Experimental) Added a click sound feature to provide audio feedback
- Sound file can be configured for every key in the Property Inspector
- Supported formats: `.wav` and `.mp3`
- Only supports the key press event for now; activation modes are ignored

### Bug Fixes

- None

### Internal / Refactor

- Major internal refactor of the test project structure and organization
- Removed `UnitTests` and added a `Tests` project with better structure
- Major refactor of the PluginCore project structure and organization
  (should not affect functionality; improves maintainability and readability)


## v0.2.1.0

### Features / Improvements

- Added `custom-paths.ini` as a backup plan if auto-detection still fails to locate the Star Citizen installation path
- Users can manually add installation paths to `custom-paths.ini` located in the plugin root folder
- The plugin checks these paths if auto-detection does not find a valid installation
- Instructions for editing `custom-paths.ini` are included in the file

Path to plugin: `%APPDATA%\Elgato\StreamDeck\Plugins\com.jarex985.scstreamdeck.sdPlugin`

### Bug Fixes

- Fixed an issue where auto-detection was too restrictive and would miss valid installation paths

### Internal / Refactor

- Improved error handling and logging for installation path detection


## v0.2.0.0 - Minor Release

> [!WARNING]
> **Note: Keybindings from earlier Plugin Versions inside Stream Deck App will be reset due to internal changes.**

### Features / Improvements

- None

### Bug Fixes

- Corrected mouse wheel direction mapping for Star Citizen
- Fixed issues with action parsing and unbound actions
- Minor UI and CSS improvements

### Internal / Refactor

- Removed some debug logging and cleaned up comments
- Updated collection initializations
- Refactored handler registration and restricted visibility for cleaner architecture
- Streamlined `SmartToggleHandler` execution for clarity and reliability
- Modularized input executor and keybinding loader for better error handling
- Consolidated `ActivationModeHandler` metadata into the execution context

## v0.1.0.2

### Features / Improvements

- None

### Bug Fixes

- Press & Delayed Press now execute correctly as long as the key is held down
- Updated CSS to prevent pointer events on dropdown overlays

### Internal / Refactor

- Cleaned up comments and removed unused code
- Improved logging messages for better clarity

## v0.1.0.1

### Features / Improvements

- Added a basic UI theme (Concierge color scheme)
- Added the default key SVG

### Bug Fixes

- Minor bug fixes

## v0.1.0.0

### Features / Improvements

- Initial release
