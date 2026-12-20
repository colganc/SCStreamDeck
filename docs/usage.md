# Usage

## Telemetry keys

The telemetry keys (`Smart Key`, `Deceleration`, `Travel` and others) show live values from Star Citizen's local telemetry API (vitals, environment, ship state and more) and change the key's text, image and colors based on them.

Requirements:

- The game's telemetry server must be enabled (it is off by default). See the [telemetry setup guide](https://github.com/Jarex985/SCStreamDeck/blob/main/PluginCore/Protos/README.md).
- Your character must have spawned. Until then the key shows the default appearance with `—`.
- Ship values (speed, shields, ...) only exist while you are seated; about 3 seconds after you leave the seat the key falls back to its Default section.
- The list of attributes is read from the installed game (`StarCitizen.exe` of the channel you selected in the Control Panel), so it always matches your game version. If the game cannot be found, a built-in list is used. The protocol that was read is exported next to the plugin log as `telemetry-protocol.proto` (readable) and `telemetry-protocol.desc` (binary, for `grpcurl -protoset`).

## Smart Key

Use `Smart Key` when a key should look and act differently depending on **several attributes at once**, for example a warning light that appears only when the ship is **landed AND low on hydrogen fuel**. A key with no conditions and one press action simply runs that action when pressed.

1. Drag `Smart Key` onto a key and open the Property Inspector.
2. (Optional) Pick a Display attribute. It only feeds `{value}` and `{label}` in the rule texts.
3. Add a Rule and build its **When** part: choose `All of these (AND)` or `Any of these (OR)`, then add conditions. Each condition has its own attribute, operator and value (for example `Is Landed` is `On`, `Hydrogen Fuel` is less than `20`).
4. In a rule's Text you can print any attribute with `{value:attribute.path}`, for example `REFUEL\n{value:vehicle.state.flight.instruments.hydrogen_fuel}`.
5. Rules are checked in order and the first one that matches wins. A condition on an attribute that has no data (for example ship values while you are on foot) is false, so such a rule does not match. The Default section applies when no rule matches.
6. Each rule (and the Default section) has a **Press** list: add one or more actions, optionally with a delay in ms before each one. A Star Citizen action can use the existing **Keyboard press** method or the **Telemetry API action** method. Keyboard actions without a delay behave like a normal key: if all actions of the rule are like that, they are pressed together and held until you release the key; as soon as one action has a delay or is a telemetry API, flag, vJoy, URL or reset action, the steps run in order and keyboard actions are short taps. Telemetry API actions trigger once when their step runs; holdable actions can optionally be given a fixed hold duration (up to 10 seconds). Pressing again while a sequence is still running is ignored. An action can also switch a [flag](#flags), change a [vJoy device](#vjoy-actions) or [open a web page](#open-url-actions) instead of running a Star Citizen action.
7. A rule can also switch [flags](#flags) when it becomes active (**Sets flags**), and its conditions can test them.

Rule options:

- Display attribute: Set a Label (used for `{label}`) and the number of Decimals. Tick **Abbreviate** to shorten big numbers with `k`, `m` and `b` (`100,000` becomes `100k`, `100,000,000` becomes `100m`); Decimals then limits the decimals of the shortened number. Gauges (health, oxygen, ...) also offer a `percent` value.
- Conditions on numbers: is less than / at most / greater than / at least / between / equals / does not equal
- Conditions on On/Off values and enums (for example `Locomotion`): is / is not
- Conditions on text values: is / is not / contains / does not contain. Contains is a case-insensitive search for the value anywhere in the text (like `*value*`); wildcards such as `a*b` are not supported.
- Per rule: Text (`{value}` and `{label}` are replaced, `\n` is a new line), Image (.png/.jpg/.bmp/.gif), Text and Back colors, an optional Flash, and Press actions
- Sound: a .wav/.mp3 played once each time the rule becomes the active one (not for the Default section, and not when the key first appears). **No replay** (ms, optional): the sound is not played again until that many ms after it last played, even if the rule becomes active again
- Flash: enter a time in ms (minimum 250). While that rule is active the flashed part is shown for that long, then hidden for the same time, repeating. Empty = no flashing. **Flashes** chooses what blinks: **Text** (default; background and image stay), **Background + image** (the text stays; the background and image turn black while off) or **Everything** (all blink; the key is black while off)
- Press sound: a .wav/.mp3 played when a press action runs.

Press actions run for the rule that is active when you press the key. Keyboard actions require the game keybindings to be loaded. Telemetry API actions require a running game with the local telemetry API enabled, and may require the telemetry passphrase in the Control Panel; they are selected from the actions currently available from the game. Telemetry API actions and local actions can run when no telemetry frame is currently available (a `Smart Key` that reads no attribute does not wait for telemetry).

Example toggle on one key: Rule 1 = `Gear` is `Deployed` shows "Gear DOWN" and presses the landing gear action; the Default section shows "Gear UP" and presses the same action, so the key always shows and does the right thing.

Example warning light: Rule 1 = ALL of `Is Landed` is `On`, `Hydrogen Fuel` is less than `20`; set a red image, Flash `1000` and a sound.

### vJoy actions

A press action can drive a [vJoy](https://github.com/BrunnerInnovation/vJoy) virtual joystick, for example to move a throttle axis to a preset or to press a button that is bound in Star Citizen. Install vJoy (the Brunner Innovation 2.2.2.0 build for Windows 10/11) and enable the device, axes and buttons you need with `vJoyConf` first; the plugin only sets values and cannot create or configure devices.

In the **Press** list of a rule, change the action type from `Star Citizen action` to `vJoy`, pick the device (1-16) and then either:

- **Axis** (`X`, `Y`, `Z`, `Rx`, `Ry`, `Rz`, `Slider`, `Dial`): `Set to` a position in percent (0 = minimum, 100 = maximum), or `Increase by` / `Decrease by` a step in percent. vJoy cannot report an axis position, so the plugin remembers what it set; an axis that was not set yet starts at 50% when nudged.
- **Button** (1-128): `Pulse` (short press), `Hold while pressed` (only held when it is the single action without delay, otherwise a short press), `Toggle`, `Set on` or `Set off`.

vJoy actions can be mixed with other actions and delays in one list and work without telemetry. The device is taken over when first used and stays with the plugin until Stream Deck stops it; in Star Citizen, bind the vJoy device in the controls menu. If the driver is missing or the device, axis or button is not enabled, nothing happens and the reason is written to the plugin log.

**Rules can test the last value set on vJoy.** The attribute list of a condition (on Smart Key rules and on the Config key's template group rules) has a **vJoy** group with every axis and button of the devices configured in vJoy: `Device 1 axis X (%)` is a number from 0 to 100, `Device 1 button 3` is on or off. The values are the ones the plugin last set, so an axis or button that was not set since Stream Deck started has no value and a condition on it is not met. A key and the template group rules are checked again right after each vJoy change, so a rule can, for example, switch the look of a key depending on the throttle preset you chose.

### Open URL actions

A press action can open a web page in your default browser (a new tab when a browser window is already open), for example the wiki page of the ship you are flying.

In the **Press** list of a rule, change the action type to `Open URL` and fill in the address, for example `https://starcitizen.tools/{ship}`. The address can contain `{ship}` (the name of your ship, for example `Gladius`), `{class}` (its class name, for example `AEGS_Gladius`) and `{manufacturer}` (for example `Aegis Dynamics`); they are percent-encoded for you. Without a ship (or without telemetry) the tokens are empty, so `https://starcitizen.tools/{ship}` opens `https://starcitizen.tools/`. Only `http` and `https` addresses are opened (an address without a scheme gets `https://`).

Open URL actions can be mixed with other actions and delays in one list and work without telemetry. To open a page only in a ship, give the rule a condition on the ship's name.

### Calculated attributes

Besides the game's attributes, rules (on all telemetry keys) can test attributes the plugin calculates, listed under `Calculated`:

- `Vertical distance at cut-off (m)`: the vertical speed (`Vertical Speed Indicator`) times the radar cut-off in seconds (10 s by default; change it with the [Setting keys](#setting-keys)), i.e. how far you would climb (positive) or drop (negative) in that time at the current vertical speed.
- `Radar altitude at cut-off (m)`: the current `Radar Altitude` plus that vertical distance, i.e. the expected height above the ground at the cut-off if you keep the current vertical speed. A value of 0 or less means a crash by then.
- `Hydrogen fuel (%)` and `Quantum fuel (%)`: the tank in percent (the game reports a fraction, 0.5 = 50%).

The numbers above have no value while their source is not sent: the vertical distance needs the vertical speed, the radar altitude needs the radar altitude as well, and the fuel percentages need the fuel value.

The **cut-offs** are switches like [flags](#flags) with three values: `On`, `Off` and `Unavailable`. `Unavailable` means the game does not send what the cut-off is calculated from (for example no speed when you are not in a ship or the ship is off), so you can test for it in a rule (`Over speed` is `Unavailable`). They always have a value, even without telemetry, and `Unavailable` does not count as telemetry for the Default look and press actions.

- `Radar cut-off`: `On` while descending and the ground is reached within the RADAR cut-off seconds at the current vertical speed, otherwise `Off`. Needs the vertical speed and the radar altitude.
- `Hydrogen fuel low` and `Quantum fuel low`: `On` when the tank is at or below its level (25% by default, H-FUEL / Q-FUEL setting), otherwise `Off`. Needs the fuel value.
- `Over speed`: `On` when the speed is equal to or greater than the O-SPD setting (200 m/s by default), `Off` when it is less. Needs the speed.
- `Drift`: `On` when the speed is between 0.1 m/s and the D-SPD setting (3 m/s by default), `Off` otherwise (standing still or faster). Needs the speed.

Example crash warning: `Radar cut-off` is `On` (flash and sound), or `Radar altitude at cut-off (m)` is less than `50` together with `Vertical distance at cut-off (m)` less than `0` (descending). Example speed warning: `Over speed` is `On`. Rules made with the former `... in 5 s` / `... in 10 s` and `... at close / far cut-off` attributes keep working: they now all follow the single cut-off.

## Setting Keys

Use the three `Setting` keys or the `Settings Dial` to change values while flying instead of setting them in stone. The names are at most 6 characters to fit on a key. The settings, in the order `Setting Select` and the dial cycle through them:

- **RADAR** (default 10 s): the radar altitude cut-off above, 1 to 20 seconds in steps of 1 second.
- **H-FUEL** and **Q-FUEL** (default 25% each): the hydrogen and quantum fuel level at which `Hydrogen fuel low` / `Quantum fuel low` turn `On`, 0 to 100% in steps of 5%.
- **O-SPD** (default 200 m/s): the speed from which `Over speed` is `On`, 50 to 1000 m/s in steps of 50.
- **D-SPD** (default 3 m/s): the upper speed of `Drift` (the lower speed is fixed at 0.1 m/s), 0.5 to 10 m/s in steps of 0.5.
- **DIST** (default 10 km): the target distance of the `Distance` key, 5 to 100 km in steps of 5.
- **DECEL**: manages the recorded `Deceleration` runs. `Setting Select` shows the name and the number of runs saved for the current ship and master mode (`3 RUNS`; `0 RUNS` without a ship). `Setting Decrease` (**CLEAR**) removes the recorded runs of the ship you are flying, in every master mode (SCM and NAV); other ships keep theirs, and nothing happens without a ship in telemetry. `Setting Increase` (**REC**) arms a recording like pressing the `Deceleration` key (nothing happens while one is already armed or recording).
- **SOUNDS** (default ON): switches the sounds of rules (the sound of a rule that becomes active) on or off. Press `Setting Decrease` for OFF and `Setting Increase` for ON. Press sounds (the click sound of a key) are not affected. A sound that would have played while SOUNDS is OFF is skipped, not played later.
- **GROUP**: switches the active [template group](#template-groups). `Setting Select` shows the name of the active group (`Default` when none is active, meaning the main templates). `Setting Decrease` (**PREV**) and `Setting Increase` (**NEXT**) activate the previous / next group; the main templates come before the first group and after the last one. Nothing happens while no groups exist. The active group is global (shared by all keys and sets) and saved in `%APPDATA%\SCStreamDeck\telemetry-active-template-group.json`.
- **UEC**: `Setting Select` shows the UEC you earned or lost this session (`2.5k`, `(500)`, `0`; `—` without a balance). Both `Setting Decrease` and `Setting Increase` (**RESET**) restart the count from your current balance, like the `Reset UEC count` press action (see [Tracking UEC](#tracking-uec)).

1. Either drag `Setting Select`, `Setting Decrease` and `Setting Increase` onto three keys, or drag `Settings Dial` onto a Stream Deck+ dial.
2. `Setting Select` shows the selected setting and its value (`RADAR` / `10 s`). **Press it** to select the next setting; after the last one it starts again at the first.
3. On the dial, rotate left / right to lower / raise the selected setting by one step, and press it to select the next setting. Its touch display shows the setting and current value in the center, with the left- and right-turn effects on either side. Each panel is one centered cell; all panels and settings share one font size, chosen to fit the tightest template text. The dial key face says **Settings**. **Settings Dial box templates** in the Property Inspector customize each panel. Templates support `{label}`, `{name}`, `{value}`, `{step}`, `{unit}`, `{decrease}`, `{increase}` and `{value:attribute.path}`; write `\n` for a line break. With separate keys, `Setting Decrease` and `Setting Increase` lower / raise the selected setting by one step and only show that change (`-1 s`, `+5%`, `OFF`, `ON`); the value is on `Setting Select`. The calculated attributes use the new value immediately, on every key.
4. The values are global (shared by all keys and sets) and saved in `%APPDATA%\SCStreamDeck\live-settings.json`, so they survive restarts and plugin updates. The setting each set has selected is saved too, so every set is back at the same setting when the plugin starts again (a saved setting that the set no longer cycles through is replaced by its first one).
5. **Sets**: you can have any number of sets of Setting keys or dials, for example one for flying and one for the ship's systems. Give the three keys or dial of a set (and only those) the same name in the **Set** field of their Property Inspector; actions without a name form the default set. Every set has its own selection, so `Setting Select` or `Settings Dial` of one set does not change what the actions of another set adjust. On the `Setting Select` key or `Settings Dial` of a set, the **Settings** checkboxes choose which settings the set cycles through (all by default; at least one stays checked). Names are not case sensitive.
6. Rules, images, colors, flash, sounds and **format templates** work as on `Smart Key`. On the Settings Dial, active-rule colors apply to all three touch-display panels by default; each panel can independently choose a shared format template to override its text and background colors. The key face continues to use the active rule's format. Rules can test `Settings › ...` (for example to turn a key red at the lowest value) and `Selected setting` (of the key's own set). Texts can use `{value}` (with unit), `{name}`, `{change}`, `{step}`, `{unit}`, `{label}` and `{value:attribute.path}`; the defaults are `{label}\n{value}` (Select) and `{change}` (Decrease and Increase).

## Smart Dial

The **Smart Dial** turns a Stream Deck+ dial into three independent Smart Keys. Drag it onto a dial, then choose **Left**, **Center** or **Right** in its Property Inspector to configure that panel's telemetry attribute, rules, appearance and actions. Each panel supports the same rule conditions, images, colors, format templates, flash, sounds, flags and press actions as Smart Key.

- Tap a panel to run its active rule's actions.
- Rotate left or right to run the left or right panel's active rule actions once per encoder tick.
- Press the dial to run the center panel's active rule actions. A dial press can hold a keyboard binding until the dial is released; panel taps and encoder rotations send a short press.
- Each panel's rules and appearance are independent. The dial key face follows the Center panel.

## Deceleration Key

Use `Deceleration` to see how far you will still travel, and how long it will take, until a value reaches zero while it is dropping. For the ship's speed in m/s the cumulative units are meters, so the key answers "how much distance do I need to stop?".

1. Drag `Deceleration` onto a key and open the Property Inspector.
2. Pick a numeric attribute (for example `Vehicle State Flight Instruments › Speed`).
3. For the live rate (used for attributes other than ship speed) set the **Window** (ms, default 1000): the key compares the value now with the value one window ago. A longer window gives a steadier estimate, a shorter one reacts faster.
4. Choose what to **Show**: units and time, units only, or time only. **Divide by** changes the order of magnitude of the displayed units (1000 turns meters into kilometers; pick a preset or type your own); rules still test the estimate in the attribute's own unit (meters), not the divided number. and **Unit** is the suffix shown after them, for example `km`. **Round units** / **Round time** round to a multiple in the displayed unit (for example 0.5 shows 2.0 km instead of 1.96 km, 50 shows 1,950 m instead of 1,963 m); empty keeps one decimal.
5. Rules work like those of `Smart Key`: each rule combines conditions (all / any) on **any attributes** and on the estimate itself (`Estimate (units)` in the displayed unit, `Estimate (time, s)`). Example: "Estimate (units) is less than 2 AND Is Landed is Off" turns the key red when you are braking within 2 km of standing still while flying. A condition on the estimate is false while there is no estimate. Rules, images, colors, flash, sounds and several press actions per rule work as on the `Smart Key`. Texts can use `{units}`, `{time}`, `{value}` (the selected output), `{label}` and `{value:attribute.path}` for any attribute. Rules saved earlier with a single comparison are converted to a condition on the estimate when you open the settings.

For the ship's speed the key uses the deceleration your ship actually showed (the **DECEL** setting on the [Setting keys](#setting-keys) can clear the recorded runs of the current ship or start a recording):

1. Press the key. It shows `Armed`; the plugin waits until the speed starts falling from a steady speed of at least 20 m/s.
2. Release the throttle and let the ship slow to a stop. The key shows `REC` and the speed, and `Saved` with the number of runs for this ship when the speed reaches zero.
3. From then on the key shows the distance and time to stop from the current speed, using the recorded runs of the same ship and master mode (SCM and NAV decelerate differently) at about the same atmospheric density; densities between two recorded ones are interpolated. Record runs at different speeds and in atmosphere to improve it. Newer runs weigh more, which follows changes in cargo or loadout. A leading `~` means the estimate goes beyond the recorded speeds or densities.

The **Armed**, **Recording**, **Saved** and **Discarded** states each have their own look at the bottom of the Property Inspector (text, image, sound, format template, colors, flash, flags). While one of them is shown it replaces the rules and the Default look; pressing the key still runs the press action of the rule that would otherwise apply. Their texts can use `{state}`, `{speed}` (m/s), `{runs}` (for example `3 runs`, after a save), `{reason}` (after a discard), `{label}` and `{value:attribute.path}`; empty uses `Armed / release / throttle`, `REC` and the speed, `Saved` and the run count, `Discarded` and the reason. Saved and Discarded stay for four seconds.

A run is discarded when the speed rises again, you boost, land or change ship, the speed stops falling for 10 seconds, or you press the key again while armed or recording (that press only cancels and does not run the rule's press action; the press that arms the recording still runs it). Without a recorded run for the current ship the key shows `—`. Profiles are stored in `%APPDATA%\SCStreamDeck\deceleration-profiles.json`, so they survive plugin updates.

**Live rate** (any attribute other than speed) assumes the value keeps dropping at the rate seen over the window: time = value / rate and units = value² / (2 × rate). It needs one full window of history first, and while the value is not clearly decreasing (constant, increasing, already zero, or no data) the key shows `—` and uses the Default section.

## Tracking UEC

Use `Smart Key` to watch your in-game UEC balance and how much you earned or lost during the session (this replaces the former `UEC Tracker` key).

1. Drag `Smart Key` onto a key and give a rule (or the Default look) the text `{uec_balance}\n{uec_change}`. `{uec_balance}` is your current balance and `{uec_change}` the change since the session started, in accounting style: `800` for a gain, `(800)` for a loss, plain `0` when nothing changed. A line that contains `{uec_change}` is drawn in green for a gain and in red for a loss. Both values are abbreviated to keep the text large: from 1,000 as `1.5k` (up to one decimal), from 1,000,000 as `1.25m` and from 1,000,000,000 as `1.25b` (up to two decimals), for example `(12k)` for a loss. `{value:actor.state.uec_balance}` and `{value:calculated.uec_change}` print the exact balance and the change in accounting style.
2. Rules can test the balance (`Actor State › State › Uec Balance`) and the change (`Calculated › UEC change this session`), for example to turn the key red below a balance or when you lost more than a set amount.
3. **Reset the count** in one of two ways: add the press action `Reset UEC count` to a rule's **Press** list (it can be mixed with other actions and works without telemetry), or select the **UEC** setting on the [Setting keys](#setting-keys) and press `Setting Decrease` or `Setting Increase`. The change restarts at 0 from your current balance.
4. A new session also starts by itself when the balance was unavailable for more than a minute (for example the game was restarted). All keys share the same session, so changing pages or profiles does not lose it.

The keys need the game's telemetry server to be enabled and show `—` while no balance is received.

## Travel Key

Use `Travel` to measure how long something takes and how far you travelled meanwhile, for example to record a trip or to find the distance needed for a smooth approach, departure or maneuver in a tight space. Like `Deceleration`, one key both shows the result and reacts to being pressed.

1. Drag `Travel` onto a key. It has three looks, each with its own text, image, colors, **format template**, flash, sound and extra press actions:
    - **Start**: shown while no measurement was started yet (default text `Start`). Pressing the key starts a measurement.
    - **Running**: shown while measuring (default text `{elapsed}\n{distance}`). It shows the **elapsed time in minutes and tenths of a minute** (`3.4 min`) and the **estimated distance** in whole meters (`850 m`), switching to kilometers with two decimals from 1 km (`1.26 km`). Pressing the key stops the measurement and the values freeze.
    - **Stopped**: shown with the frozen values after a stop (default text `{elapsed}\n{distance}`). Pressing the key starts a new measurement.
    - **Unavailable**: a list of rules (conditions on any attribute, like `Smart Key`; default text `Unavailable`). While one of them matches, the key shows that rule's look and does nothing when pressed, so you decide when the key is shown and usable, for example "Speed is greater than 10". Without rules the key is always available. Be aware that an unavailable key cannot stop a running measurement either.
2. The distance is the ship's speed (`Vehicle State Flight Instruments › Speed`) integrated over time: every telemetry update adds the average of the previous and the current speed multiplied by the time between them (trapezoid rule). That is more exact than multiplying the latest speed by the time, and because speed is a magnitude it follows the path you flew (turns and back-and-forth moves add up) rather than the straight line between start and end. The measurement keeps counting while the key is not on the visible page. Time without speed (you left the seat, or the game stopped sending telemetry) is not counted, so the distance can then be lower than the real one; the elapsed time always keeps running until you stop.
3. Conditions in the Unavailable rules can test `Travel › State` (Idle, Running, Stopped), `Travel › Elapsed (min)` and `Travel › Distance (m)`, besides any telemetry attribute. Texts can use `{elapsed}`, `{distance}`, `{state}`, `{label}` and `{value:attribute.path}`.

The key needs the game's telemetry server to be enabled.

## Distance Key

Use `Distance` to get an alert at the moment you have to start braking in order to stop at a certain distance from where you pressed the key.

1. Set the target distance in the **Target (km)** field of the key's Property Inspector. Leave it empty to use the **DIST** setting of the [Setting keys](#setting-keys) instead (5 to 100 km in steps of 5 km, default 10 km; read while the key runs, so changing it takes effect at once).
2. Drag `Distance` onto a key. In its Property Inspector set the **Max alert (s)** time (the longest the alert look stays, 1 to 600 seconds, default 30). The key has three looks, each with its own text, image, colors, **format template**, flash, sound and extra press actions:
    - **Off**: the default look, also shown after an alert (default text `{label}\n{target}`). Pressing the key starts counting.
    - **Running**: shown while counting (default text `Running\n{remaining}`). Pressing the key switches it off.
    - **Alert**: shown when you have to start braking now (default text `BRAKE\n{remaining}`), until your speed drops below 100 m/s (once it was at or above it during the alert), the target distance is reached or the maximum time has passed, whichever comes first; then the key goes back to Off. Pressing the key switches it off.
    - **Unavailable**: rules like those of the `Travel` key; while one matches the key shows that look and does nothing when pressed.

    Each of the Off, Running and Alert looks also has an **On activate** list: actions (Star Citizen actions, flags, vJoy, Open URL, each with an optional delay) that run automatically, in order, once each time the key switches to that look, without a key press (for example a flag or an action when the alert starts). They do not run when the key first appears or when you edit its settings, nor while an Unavailable rule matches. **Press** actions, in contrast, only run when you press the key while that look is shown.
3. The distance travelled is counted like on the `Travel` key (the speed integrated over time). The alert comes when the distance travelled plus the distance your ship needs to stop from its current speed reaches the target, 0.5 seconds earlier (the distance you cover at your current speed in that time) so you have time to react. The stopping distance comes from the deceleration recorded for the current ship, the same data as the `Deceleration` key uses (record runs there first; the DECEL setting arms a recording too). Without a recorded run for the current ship (or without a speed) there is no estimate, and the key only alerts when the target itself is reached; that alert ends when your speed drops below 100 m/s or after the maximum time.
4. Texts can use `{state}`, `{distance}` (travelled), `{remaining}` (to the target), `{target}`, `{brake}` (the distance needed to stop now, `—` without an estimate), `{label}` and `{value:attribute.path}`. Conditions can test `Distance › State` (Off, Running, Alert), `Distance travelled (m)`, `Distance remaining (m)` and `Target distance (m)`, besides any telemetry attribute.

The state is shared by all `Distance` keys with the same target (all keys without a **Target (km)** share the DIST setting). For several distances, use several `Distance` keys with different **Target (km)** values; they count independently. The key needs the game's telemetry server to be enabled.

## Config Key and format templates

Use the `Config` key to create what the telemetry keys share. Drag `Config` onto any key (it does nothing when pressed) and open its Property Inspector; it has five sections: **This key**, **Flags** (see [Flags](#flags)), **Format templates**, **Template groups** and **Template group rules** (see [Template groups](#template-groups)). Templates are no longer edited on the telemetry keys themselves, which only pick them.

**This key** is optional and gives the `Config` key itself a look: enter a Text (`\n` is a new line) and pick a template, and the key is drawn with that template's colors, image and flash (it follows the active template group too). Without text and template the key keeps its default icon.

All telemetry keys (`Smart Key`, `Deceleration`, `Travel`) can use a template. A template is a named look that bundles **text color, background color, image and flash interval**, for example a `warning` template with yellow text on red that flashes every 500 ms.

1. On the `Config` key click **New template**, give it a name and set colors, image and flash.
2. On a telemetry key, in any rule (or the Default section), pick it in the **Template** row.
3. Change the template once and every rule using it, on every telemetry key, follows.

Anything you set on the rule itself (its own colors, image or flash) overrides the template, so a rule can use a template and still differ in one detail. Templates are shared by all telemetry keys (they are stored in the plugin's global settings, not in the key, so they are not part of an exported profile). Deleting a template makes rules that used it fall back to their own settings. Templates you made before this version are still there; only the place to edit them moved.

Stream Deck can lose the plugin's global settings when the plugin is installed again, so the plugin also keeps a copy of the templates in `%APPDATA%\SCStreamDeck\telemetry-format-templates.json` and restores it when a `Config` or telemetry key finds no templates at all. If you delete every template on purpose, the copy is emptied too and nothing is restored.

## Template groups

A template group is a set of templates for one purpose, for example a color scheme per scenario (combat, mining), per ship or manufacturer, or a brighter and a darker set. Switching the active group changes the look of existing keys without editing them.

1. Create your **main templates** as above and use them in your rules. These are the `Default` group.
2. On the `Config` key, in **Template groups**, click **New group** and give it a name (for example `Combat`).
3. Click **Copy main templates** to add a copy of every main template whose name the group does not have yet, then edit the copies (colors, image, flash). You can also add a template by hand; it only has an effect when a main template has the same name.
4. Repeat for more groups. Switch groups with the **GROUP** setting of the [Setting keys](#setting-keys).

While a group is active, a rule that uses the template `warning` shows the group's template named `warning` (names are compared ignoring upper and lower case and surrounding spaces) instead. The group's template replaces the main one completely, and anything set on the rule itself still overrides it. Main templates the group has no counterpart for keep their main look, so a group can restyle only some of them. Rename a main template and its copies in the groups together so the names keep matching.

Groups are stored in the plugin's global settings, so they are not part of an exported profile; like the templates, a copy is kept in `%APPDATA%\SCStreamDeck\telemetry-template-groups.json` and restored when Stream Deck loses them. If the active group is deleted the main templates are used again.

### Template group rules

Instead of switching groups by hand, rules can activate them. On the `Config` key, in **Template group rules**, click **Add rule** and set:

- **When**: conditions on any attribute or flag, exactly like the conditions of a `Smart Key` rule (`All of these (AND)` / `Any of these (OR)`). A rule without conditions always matches.
- **Activate**: the group to activate, or `Default (main templates)`.

The rules are checked in order and the first one that matches wins. There are two operating modes, chosen by the **Fallback** (**No rule matches**) setting below the rules:

- **None (keep the active group)**, the default: the winning rule's group is activated when that rule *becomes* the matching one, not continuously, so you can still switch groups by hand with the **GROUP** setting; the rule only takes over again when the matching rule changes (for example another rule matches, or you edit the rules). While no rule matches, the active group stays as it is.
- **A group** (or `Default (main templates)`): the rules decide completely. The matching rule's group, or the fallback group while no rule matches, is kept active, so a manual switch with the **GROUP** setting is undone right away. The fallback also works with no rules at all.

Examples: Rule 1 = `Flags › Combat` is `On` → `Combat`; Rule 2 = `Is Landed` is `On` → `Default`. Or one rule per ship manufacturer, testing a text attribute with `contains`.

The rules are stored in the plugin's global settings (a copy is kept in `%APPDATA%\SCStreamDeck\telemetry-template-group-rules.json`) and are checked by the plugin itself, so they run whether or not the `Config` key is on a visible page. While at least one rule exists the plugin keeps the telemetry stream open to check them.

## Flags

A flag is a named on/off switch shared by all telemetry keys, for example a **master warning** or **preflight check done**. Rules can test a flag, rules can switch it, and a key press can switch it.

1. On the `Config` key click **New flag**, give it a name and choose its **Starts** value (On/Off). Flags are stored in the plugin's global settings (a copy is kept in `%APPDATA%\SCStreamDeck\telemetry-flags.json`, restored like the templates). The values themselves are not saved: every flag returns to its Starts value when the plugin restarts.
2. **Test a flag**: in the conditions of a `Smart Key` rule (also on `Deceleration` and the travel keys) pick the attribute `Flags › <name>` and compare it with On or Off. A flag always has a value, so such a rule works without telemetry.
3. **Switch a flag from a rule**: each rule (and the Default section) has a **Sets flags** row. Add a flag and choose On or Off; it is applied **once each time that rule becomes the active one** (like its sound; not when the key first appears or you edit the settings; the Default section only while telemetry data is available). Rules are only evaluated while the key is on the visible Stream Deck page.
4. **Switch a flag when the key is pressed**: in the **Press** list of a `Smart Key` rule add an action, change its type from `Star Citizen action` to `Flag`, pick the flag and choose Toggle, Set on or Set off. Flag actions also work without telemetry and can be mixed with Star Citizen actions and delays in one list.

Example master warning: create the flags `Master warn` and `Preflight`.

- On the key that watches fuel, add a rule "Hydrogen Fuel is less than 20" and, in **Sets flags**, `Master warn` On.
- Put a `Smart Key` named MASTER WARN on the same page. Rule 1: condition `Flags › Master warn` is `On`, red template with Flash `500` and a sound; **Press**: Flag `Master warn` Set off (this acknowledges the warning). The Default section shows nothing special.

Example preflight switch: a `Smart Key` with Rule 1: `Flags › Preflight` is `On`, text `PREFLIGHT\nDONE` in green; the Default section shows `PREFLIGHT\nTODO` in amber. Both have a **Press** action: Flag `Preflight` Toggle. Another rule, "Speed is greater than 10" with **Sets flags** `Preflight` Off, makes the switch fall back to TODO once you take off, so it asks for the next flight's check.

## Telemetry Debug Key

Use `Telemetry Debug` to find out why a telemetry attribute does not show up. Press the key to switch the capture on (red, `DEBUG ON`, with the stream state and the number of frames received) or off (grey):

1. While it is on, raw frames of the game's telemetry stream are written, at most one every 2 seconds, to `telemetry-debug.log` in the folder of the plugin log (it is overwritten each time you switch it on).
2. Every line shows the protobuf field number, the name from the protocol and the value. Fields the game sends that the protocol does not know are marked `NOT IN SCHEMA`, and fields sent with another wire type than the protocol says are marked `WIRE TYPE MISMATCH`.
3. Fields the game leaves out are listed as `not sent, so 0/false/default` (proto3 does not send a value of 0). If you do see `0` on a key but expect another value, this is the place to check whether the game sent it.
4. When you switch it off, a summary lists the protocol attributes that were never sent during the capture.

The file stops growing at 5 MB. The key also keeps the telemetry connection open, so it works without any other telemetry key on the deck.

## Control Panel Key

Use `Control Panel` for global plugin settings:

- Theme
- Channel (`LIVE`, `HOTFIX`, `PTU`, `EPTU`)
- Custom installation paths (if auto-detection fails)
- Force Redetection
- Factory reset

![Control Panel](assets/images/control-panel.png){ style="width:50%; height:auto;" }


!!! note "What Force Redetection & Factory Reset do"
    - **Force Redetection**: Re-runs the auto-detection of your Star Citizen installation path and keybindings. Use this if you moved your installation or changed keybindings in-game.
    - **Factory Reset**: Clears cached installs, your current theme, and custom overrides, then rebuilds keybindings.
