# XML panel templates

In **Set Up**, each enabled MFD has a **Layout pack** and a **Base template** selector. The Default pack includes Winwing (768 × 768) and Wide dashboard (1366 × 768). The design size controls the scaled panel surface. Floating windows can be resized. Each slot retains its placement, rotation, controls and remembered pages independently.

The bundled **Calibration** pack contains the Winwing aperture test, edge rulers, inset outline, seated corner check and both landscape edge tests. To extend it, place the diagnostic template in `Templates/calibration/` and register it in that folder’s `pack.xml`.

## Check the Winwing bezel alignment

In Set Up, select **Calibration → Winwing aperture test** for the Winwing slot, keep its normal display and rotation, then choose **Save & Open MFDs**. A two-pixel white outline marks the inside edge of the expected 768 × 768 aperture on black. Check all four edges from your seated position and note any gap or clipping for each display. Select your usual base template afterwards.

A base template can use `fullBleed="true"` to draw its page across the aperture without the tab row or alert strip. In tabbed layouts, the tab identifies the page.

## 1280 × 800 and 1280 × 780 landscape displays

In the Default pack select the **Landscape dashboard** matching the display’s resolution for normal use or switch to the Calibration pack and select the matching **Landscape edge test** to see a two-pixel white perimeter on black. The dashboard includes ship, ground, on-foot and EVA pages. For a browser screen, enter fullscreen before checking the edges.

## Create and share a pack

To make a pack, copy the shipped `Templates/default` folder into **Open packs folder** (`%LocalAppData%/StarCitizenMobiGlass/Templates`). Change the pack ID and name in `pack.xml`. Give each base template a unique panel ID within its pack and set its name and design dimensions. Keep IDs stable across revisions. For example, use `Templates/bridge/pack.xml` with `standard.xml`, `wide.xml`, the catalogue and the `Pages/` folder alongside the manifest. To share it, zip the entire `bridge` folder. Recipients extract it directly into **Open packs folder** so the manifest is exactly one folder below the packs directory.

```xml
<pack id="bridge" name="Bridge" version="1">
  <template src="standard.xml" />
  <template src="wide.xml" />
</pack>
```

Select **Refresh packs**, choose the pack and base template for each slot, and choose **Save & Open MFDs**. If a pack is missing from the list, check the folder depth, referenced filenames and that its pack ID differs from every installed pack, including `default`. Unavailable packs fall back to Default. An unavailable base template falls back to the first template in the pack. Existing installations start on Winwing and keep saved page IDs where the page exists.

Set `fadeInMs="180"` on a page to fade it in when it opens. The range is 0–1000 milliseconds, and 0 is the default. A `<page src="…" fadeInMs="0" />` reference can override the referenced page. Fades follow the Windows animation setting and apply to desktop MFDs. Telemetry updates do not restart the fade.

A `gauge` works like a `metric` and adds an open-arc dial for health, oxygen, hunger, thirst, external temperature, body temperature, heart rate, intoxication, radiation, pressure or gravity. Its `width` and `height` size the dial. Set `animateMs="200"` to ease changes on desktop. A missing reading shows a dash and a dotted track. A zero percentage shows an empty solid track. The dial scales are provisional. External temperature spans −100 to +100 °C, body temperature 25–45 °C, and heart rate 0–200 BPM. Raw scales are 0–5 for intoxication, 0–1 for radiation, and 0–2 each for pressure and gravity. The arc stops at the end of its range. The numeric readout still shows the reported value.

Optional attributes for larger or touch displays. A layout that omits them is unchanged.

- `warnBelow` and `badBelow` on a `text`, `metric` or `gauge` switch the reading to the palette's `warning` and `danger` colours while it is under that percentage, for example `warnBelow="30" badBelow="15"`. A gauge's arc or bar changes with it. They apply to bindings that report a percentage. Other readings keep the element's colour.
- `style="bar"` on a `gauge` draws a flat bar in place of the dial, with the label on the left and the reading on the right above it. `width` sets its length and `height` its thickness, 8 by default.
- `labelSize` on a `metric` or `gauge` sets the label's font size. The default is 13.
- `<lamp label="SHLD" bind="ship.shld" x="40" y="200" width="120" height="60" />` is a cell that follows a reading. It is dim when the reading is off or unavailable, amber for a `MINOR` warning, red for `MAJOR` or `CRITICAL`, and lit for anything else. Without `bind` it stays lit.
- `<pageButton page="systems" label="SYSTEMS" x="40" y="300" width="200" height="80" />` opens another page of the current state when clicked or touched, and is highlighted on its own page. Without `label` it shows the page title. It gives a `fullBleed` layout its own navigation, and works in a remote browser screen.

Each base template can list states inline or reference a catalogue in its folder. Add a page XML file under `Pages/` and reference it with `<page src="Pages/cargo.xml" />` in the desired state. Multiple templates can reference the same page. Reference order is tab order. For a working example, compare [the Winwing base](../src/StarCitizenMobiGlass.App/Templates/default/standard.xml), its [shared page catalogue](../src/StarCitizenMobiGlass.App/Templates/default/mfd-pages.xml) and [the wide base](../src/StarCitizenMobiGlass.App/Templates/default/wide.xml). The wide base substitutes a dashboard for the first ship page and reuses the other page files. Shared manufacturer palettes and ship art remain available across packs.

## Structure

```xml
<panel id="standard" name="Winwing" designWidth="768" designHeight="768" background="#FF07131D">
  <state id="ship" when="ship" title="SHIP / FLIGHT">
    <page id="flight" title="FLIGHT">
      <text value="01 / FLIGHT" x="48" y="84" fontSize="22" color="#FF55DCEC" bold="true" />
      <metric label="RADAR ALT" bind="ship.radarAltitude" x="60" y="388" fontSize="34" color="#FFE5F1F2" />
      <rule x="48" y="170" width="672" color="#FF31505C" />
    </page>
  </state>
</panel>
```

- `panel` sets the template ID, reference canvas size and background.
- `state` selects the relevant view automatically. Supported state keys are `ship`, `ground`, `on-foot` and `eva`. An optional `when="*"` state is a fallback.
- `page` defines a selectable page. A slot restores its remembered page ID when available. Otherwise it uses the base template’s default for the state (for example, `<default state="ship" page="flight" />` inside `panel`), or the first page if no default is specified. Stock layouts reserve five top positions. Ship uses all five, ground vehicles and EVA use three, and on foot uses two. Buttons occupy five equal columns aligned with the top bezel buttons. Shorter lists leave spare positions and extra pages wrap to another row. Tab1–Tab5 select the first five positions. Next and Previous also reach later pages.
- `text`, `metric` and `rule` are the first supported elements. Coordinates and dimensions use the reference canvas.
- Text and metrics can use `bind` to read a telemetry field. A text element can use `value` for static text.

## Telemetry bindings

| Binding | Meaning |
| --- | --- |
| `ship.name`, `ship.class` | Current vehicle identity |
| `ship.speed`, `ship.heading` | Flight speed and heading |
| `ship.altitude`, `ship.radarAltitude` | Barometric and radar altitude |
| `ship.hydrogenFuel`, `ship.quantumFuel`, `ship.shields` | Vehicle systems |
| `ship.gear`, `ship.verticalSpeed` | Landing gear deployment and vertical speed |
| `ship.masterMode` | Current master mode |
| `player.mode`, `player.health`, `player.oxygen` | Player state and vitals |
| `player.hunger`, `player.thirst` | Player needs |
| `player.bodyTemperature`, `player.heartRate`, `player.intoxication` | Player vitals. Intoxication is the reported level. |
| `environment.atmosphere` | Breathable-atmosphere state |
| `environment.radiation`, `environment.pressure`, `environment.gravity` | Raw readings, with no unit conversion. Missing readings show a dash. |
| `ship.hull`, `ship.maker`, `ship.type` | Hull integrity as a percentage, the manufacturer and the vehicle type |
| `ship.shield.front`, `ship.shield.rear`, `ship.shield.left`, `ship.shield.right` | Shield faces as percentages. A two-face ship reports front and rear. A bubble reports the same value on every side. |
| `ship.landed`, `ship.vtol`, `ship.doors`, `ship.doorLock`, `ship.lights` | Landed or flying, VTOL deployment, doors open or closed, door lock and lights |
| `ship.g`, `ship.gPeak`, `ship.atmosphericDensity` | G-force now and at its peak, and outside air density |
| `ship.boost`, `ship.boostState` | Boost reserves as a percentage, and `ENGAGED`, `CRITICAL` or `READY` |
| `ship.pwr`, `ship.wpn`, `ship.thr`, `ship.shld`, `ship.cool`, `ship.qdrv`, `ship.radr`, `ship.prox`, `ship.hit`, `ship.misl` | Annunciator lamps: `NOMINAL`, `OFF`, `MINOR`, `MINOR FLASH`, `MAJOR` or `MAJOR FLASH` |
| `ship.power.weapons`, `ship.power.engines`, `ship.power.generators`, `ship.power.emitters`, `ship.power.powerplants`, `ship.power.coolers`, `ship.power.lifeSupport`, `ship.power.gravity`, `ship.power.sensors` | Power group switches, `ON` or `OFF` |
| `ship.assist.coupled`, `ship.assist.esp`, `ship.assist.gSafe`, `ship.assist.cruise`, `ship.assist.speedLimiter` | Flight assists, `ON` or `OFF`. An assist the ship does not offer shows a dash. |
| `weapons.preset`, `weapons.count`, `weapons.powered`, `weapons.ready`, `weapons.decoys`, `weapons.noise` | Active weapon preset, weapon counts and countermeasures left |
| `quantum.state`, `quantum.destination` | Drive state (`OFF`, `IDLE`, `ALIGNING`, `TRAVELLING`, `COOLDOWN`) and the destination name |
| `quantum.spool`, `quantum.calibration` | Percentages while aligning |
| `quantum.eta`, `quantum.distance` | Time and distance left while travelling |
| `quantum.start`, `quantum.progress` | Where the jump began, and how far through it the ship is as a percentage. The game sends only the distance left, so progress is measured against the longest distance seen since the drive engaged |
| `location.path`, `location.name`, `location.jurisdiction`, `location.armistice` | The location from system down to place, its last part, the jurisdiction, and `ARMISTICE` inside an armistice zone |
| `player.name`, `player.seat`, `player.crewRole`, `player.crimeStat` | Handle, seat, crew role and CrimeStat |
| `contract.title`, `contract.giver`, `contract.objective`, `contract.progress` | The tracked contract, its current objective and objectives done out of the total |
| `contract.timeLeft` | Time left on the tracked contract, such as `12m LEFT`. Blank when the contract has no deadline |
| `player.operatorMode` | What the seat is being used for: `GUNS`, `TURRET`, `MISSILES`, `SCANNING`, `MINING`, `QT NAV`, `REFUEL` or `SALVAGE`. Blank while simply flying |
| `wallet.balance`, `wallet.earned`, `wallet.spent`, `wallet.rate` | The aUEC balance, what has come in and gone out since the app first saw it, and the net per hour (shown after five minutes). The figures stay on this PC |

A `gauge` can also read `ship.hull`, `ship.shields`, each shield face, `ship.hydrogenFuel`, `ship.quantumFuel`, `ship.boost`, `quantum.spool` and `quantum.calibration`.

Unknown bindings render as an em dash. Add new elements or binding names in the renderer only when the template needs a new control or telemetry field.

## Cockpit colours and shields

The bundled manufacturer colours come from `Templates/palettes.xml`. To distribute colours with your pack, copy that file alongside its base templates. Set `palettes="palettes.xml"` on the `catalog` for catalogue-backed states or on the `panel` for inline states. Edit `<default>` for unknown manufacturers. Each palette inherits the default colours and can override `background`, `surface`, `accent`, `onAccent`, `text`, `muted`, `line`, `positive`, `warning`, `danger`, `criticalBackground`, `onCritical`, `info` and `art`. Pages can use those names directly, e.g. `color="muted"` for secondary readings. Add a `palette` with a pipe-separated `makers` list and an `accent` colour. Telemetry manufacturer names take priority, with the ship class prefix as a fallback. Use `color="accent"` on ship page elements. The default accent is cyan. The `shieldRing` element draws total shield charge clockwise from the top, around the ship artwork. Missing shield data hides the ring. Set `animateMs="200"` on a `shieldRing` to ease charge changes on desktop MFDs. For ships catalogued as quadrant layouts, four inner guides fade in around the ship. The guides show layout only. The outer ring shows the total charge.

## Fleet member tiles

`<fleetTiles x="1880" y="120" width="640" height="560" fontSize="22" columns="2" />` draws one tile per member of the joined fleet: name, condition or role, ship and speed, with bars for health, hull and shields. Bars turn amber and then red as a reading falls, and a downed or dead member's tile is outlined. `bind` chooses the list: `fleetlink.members` for everyone (the default), `fleetlink.telemetry` for your squad without VIPs, or `fleetlink.vipTelemetry` for VIPs. Everything is sized from `fontSize`, so the same element suits a small MFD and a large touch display. When the members do not fit, **Previous** and **Next** buttons page through them. The element can sit on any page, including ship and on-foot pages.
## Shield faces

`<shieldFaces x="250" y="120" width="420" height="420" fontSize="26" />` draws each shield face as its own arc round the ship, with the front at the top. A bubble shield is one full ring, a two-face shield is a front and a rear arc, and a four-face shield has front, right, rear and left arcs. An arc shrinks towards its centre as the face drains, turns amber under 50% and red under 20%, and a spent face leaves a faint red track. Each face's percentage is written outside its arc. Set `fontSize="0"` to hide the percentages. Nothing is drawn while the ship reports no faces. Place a `shipTopView` inside it. `shieldRing` is unchanged and still shows the total charge.

## Instrument-style layouts

These additions let a pack draw a page as an instrument panel: readings joined to a ship drawing by lines, pointers on scales, and the fleet as hulls. A layout that uses none of them renders as before.

**Typeface.** `<panel font="Chivo Mono">` names the typeface for the whole layout. Font files (`.ttf` or `.otf`) in a `Fonts` folder beside the template are used first, then an installed font of that name, then Consolas. Check the font's licence allows you to ship it.

**Text.** `format` builds a line from several readings: `format="DECOY {weapons.decoys} · NOISE {weapons.noise}"`. `{binding}` gives the reading as the app words it, and `{binding|0.0}` gives the bare number in that .NET number format (percentages as 0 to 100). Parts are separated with ` · `, and a part whose reading is empty is left out. `caps="true"` writes the text in capitals, and `align="right"` or `align="center"` aligns it within its `width`. With `format`, `bind` only chooses the reading that `warnBelow` and `badBelow` colour the text by.

**Show when.** Any element takes `when="quantum.state=TRAVELLING"` and is shown only while that reading has that text. `!=` shows it the rest of the time, and `|` separates several values: `when="quantum.state!=TRAVELLING|ALIGNING"`. `fleetlink.joined` reads `YES` or `NO`, and `fleetlink.orderPending` reads `YES` while an order waits for acknowledgement. A page takes `when` too, on the page or on its `<page src="…" when="fleetlink.joined=YES" />` reference: while the condition is not met the page is left out of the tabs, the page keys pass over it, and if it was open the state's first page takes its place. The page a state opens on cannot have a condition. Give a `pageButton` for such a page the same `when`, so the button goes with the page.

**Lines and bars.** `<rule dash="true" />` is a dashed line, or a dashed outline when it is more than a few pixels each way. A dashed line with `animateMs="140"` moves its dashes towards its right or lower end, one dash and gap in that time, and with `arrow="true"` it ends there in an arrowhead. The movement follows the Windows animation setting, and a remote browser screen shows the line still. `radius` rounds a filled rule, so equal `width`, `height` and twice the `radius` make a dot. `<level bind="ship.hull" x="0" y="0" width="190" height="6" warnBelow="60" badBelow="30" />` is the bar of a bar gauge on its own, for layouts that place the label and number themselves. Its track uses the palette role `track` when the palette has one.

**Pointer scale.** `<scale bind="ship.speed" min="0" max="1300" zoneFrom="1100" zoneTo="1300" x="0" y="0" width="234" height="22" />` draws a ruled line with a pointer where the reading sits between `min` and `max`. The optional zone marks part of the range in the warning colour. Scales read `ship.speed`, `ship.heading`, `ship.altitude`, `ship.radarAltitude`, `ship.verticalSpeed`, `ship.g`, `ship.gPeak`, `player.heartRate`, `player.bodyTemperature`, the `environment.*` numbers, and any percentage.

**Ship and shields side on.** `shipTopView` and `shieldFaces` take `rotate`, in degrees clockwise, so `rotate="90"` points the nose to the right. `<shieldFaces style="ellipse" ... />` stretches the arcs to the element's box instead of a circle. A full face shows no percentage. The arcs use the palette roles `shield` and `track` when the palette has them. `shipTopView` takes a `color`, and `ship.makerCode` reads the maker's short code, such as `RSI`. `<shipTopView style="outline" ... />` draws a plain dashed hull shape when the ship has no art, so its place is never empty.

**Buttons.** `pageButton` takes a `color` for the selected page in place of the accent. `<fleetAction bind="fleetlink.ack" label="ACK" ... />` draws the action as a flat accent button with that label.

**Crew pins.** `<crewPins x="760" y="296" width="540" height="110" fontSize="20" align="center" />` shows you and everyone the fleet reports aboard your hull as pins: a dot, a name, health and role. Someone hurt is amber and someone down is red.

**Fleet deck.** `<fleetDeck x="422" y="100" width="2118" height="536" fontSize="22" own="first" />` draws the joined fleet as hulls seen from above, each inside its shield arcs with its crew pinned to it, its maker, its name, where it is and its hull level. Hulls that most need a look come first. People aboard nothing sit in an **OFF SHIP** strip underneath. The rings shrink and wrap onto more rows as the fleet grows. `own` is `include`, `exclude` (leave your own hull out, for a page that already draws it) or `first`. With `limit="8"` at most eight tiles are drawn and the last stands for the remaining hulls; with `page="deck"` that tile opens the named page. A hull's badge and tint come from the palette for its maker, using the roles `maker` and `art`. When the fleet readings carry them, the line under a hull's place gives its hydrogen and quantum fuel (amber under 30%, red under 15%) and its lit warning lights, badly lit ones in red, with a count for any the plate has no room to name; a crew pin names what its person is short of (oxygen under 40%, food or water under 30%, any radiation), and on large rings what their seat is being used for. Small rings keep to the pin's colour. Someone on another shard than the fleet is marked **OFF SHARD** on their pin at every size, and counted in `fleetlink.summary`. `fleetlink.shard` reads `WRONG SHARD` while you are the one who is elsewhere and is empty otherwise, so `when="fleetlink.shard=WRONG SHARD"` can show a warning.

**Fleet map.** `<fleetMap src="map.json" x="422" y="96" width="2118" height="544" fontSize="18" />` draws where you and your fleet are as up to three round plates: the system, the planet you are at with its moons and stations, and the body you are on. The system plate carries everything round the star to scale: planets and jump points by name, and stations, Lagrange points and landing zones with a name wherever there is room. The planet plate does the same for what orbits it, and the body plate for what is on it. The place enlarged on the next plate is ringed and lettered. Each occupied place has a tag beside its plate listing the hulls there and the people off ship, a jump is a marker on a straight track, and people with no known position sit in an **UNKNOWN / DEADSPACE** strip. Your own place and jump come from your own game, so the map needs no fleet, and in a fleet your own reading replaces the fleet's for you. With nobody but you on the map there are no tags: each plate fills its share of the width, your place is named on the plate in the accent colour, and a jump is named beside its marker. Without your own position the plates follow the busiest place. With nobody at a planet (between planets, or before the game gives a place) the system shows large with a plate for each of its planets beside it: your system, else the one last shown, else the first in the file. A planet's plate there has its landing zones and close stations under its name, and a planet with nothing in orbit shows its surface.

`view` picks what the map shows: `track` (the default) follows you as above, a system's name shows that system with each of its planets whatever you are doing, and `all` shows every system side by side. People in a system that is not shown go to the strip with where they are. `view="choice"` leaves it to the page's buttons: `<pageButton page="map" view="Stanton" label="STANTON" … />` picks that view (and opens the page from another one), is highlighted while its view is showing, and the page's own key, pressed again while the page is open, steps through the views its buttons offer. The choice lasts until the app closes. `limit="2"` keeps the two plates nearest you, for a small map beside other things; between planets that is the system and the planet you are bound for.

 `src` names a JSON file beside the template:

```json
{ "places": [{ "name": "Yela", "system": "Stanton", "kind": "moon", "parent": "Crusader", "x": -19022916000, "y": -2613996000, "r": 313000 }],
  "belts": [{ "name": "Yela ring", "system": "Stanton", "parent": "Yela", "inner": 482000, "outer": 782000 }] }
```

Positions are metres from the system's star, `r` is a body's radius, and `parent` names the planet or moon a place is on or round (leave it out for places round the star). `kind` is `star`, `planet`, `moon`, `city`, `station`, `gateway`, `lpoint`, `outpost`, `cluster`, `array` or `poi`. Names are matched to what the game reports by their letters and digits alone, so `Grim HEX` and `GrimHex` are the same place. A place can also carry `"short"`, written on the map in place of a long name (`ARC-L1` for `ARC-L1 Wide Forest Station`), and `"aliases"`, other names the game gives it. The game calls a system `Nyx System` where the file says `Nyx`; that is understood without an alias.

The deck, the map and the crew pins need a FleetLink plugin that reports each member's hull, shield faces, place and jump.

**Look at a page without the game.** `TelemetryHarness --render <template.xml> <out.png> [scene] [fleet] [page]` draws one page to a PNG at its design size with made-up telemetry and a made-up fleet. Scenes are `flight`, `damaged`, `quantum`, `spool`, `foot` and `eva`; fleets are `none`, `squad`, `wing`, `split` and `large`. Set `EDGE_RENDER_PLACE` to put the made-up viewer somewhere else, written as the game does: `Nyx System/Nyx/Nyx I`. Set `EDGE_RENDER_VIEW` to a map view (`all`, or a system's name) to draw a `view="choice"` map that way.

## Suit wireframe

Place `<suitWireframe x="274" y="166" width="220" height="454" color="#FF6599A6" />` on a page to draw the front of the suit at that position and size. It scales uniformly and uses a single neutral colour. Pair it with `player.health` for live overall health. The diagram does not indicate individual injuries.

## Remote browser MFDs

Enable a slot in **MFD setup**, tick **Remote browser screen**, choose its layout pack and base template, and select the gaming PC's LAN address. Choose **Save & Open MFDs**. Open the displayed URL on a browser on the same trusted network, for example `http://192.168.1.20:2943/mfd2` for MFD 2. Allow the companion through Windows Firewall on the private network if prompted. The URL serves anyone who can reach it on that interface.

Use **Fullscreen** (or the browser's own fullscreen mode) and tap the rendered tab buttons. Each slot has independent page selection. Two browsers on the same slot share its page. Browser mode needs no Windows monitor assignment. The browser reconnects when that slot reopens. Touch controls only select companion pages.

## Fit a panel to its bezel

In **MFD Setup**, select the physical display and **Fullscreen MFD** for the slot. Assign keyboard shortcuts or joystick buttons to **OffsetLeft**, **OffsetRight**, **OffsetUp** and **OffsetDown** in that slot’s binding list. Each press moves the complete panel one display pixel in the direction you see, including with a rotated layout.

Choose **Calibrate bezel…** and adjust the live outline from your usual seat. The four insets shrink the visible rectangle independently. X and Y shift the whole rectangle at its current size. The assigned buttons also work in this dialog. **Reset** zeros the six values. Choose **Use calibration**, then **Save & Open MFDs** to keep them. With a fullscreen panel open, further bound nudges apply immediately and are saved for that slot.
