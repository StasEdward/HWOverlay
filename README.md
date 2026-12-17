# HWOverlay

A lightweight Windows 11 overlay that shows your PC's sensors on top of other windows: temperatures, load, clocks, power, fan speeds, voltages, memory, disks and network.

There are three panels, each with its own sensors, position and size. Clicks pass through them, and they never take focus.

<table>
  <tr>
    <td width="42%" valign="top"><img src="docs/images/cards.png" alt="Cards panel: CPU and GPU cards with temperature graphs and a list of other sensors"></td>
    <td valign="top">
      <b>Cards</b>: big numbers with a graph of the last minute.<br><br>
      <img src="docs/images/minimal.png" alt="Minimal panel: one line of text each for the CPU, GPU, 12V-2x6 connector, memory, fans and SSDs"><br>
      <b>Minimal</b>: a few lines of text. The 12V line in this picture is made from test data.<br><br>
      <img src="docs/images/full.png" alt="Full panel: every sensor in four columns"><br>
      <b>Full</b>: every sensor found in the PC.
    </td>
  </tr>
</table>

## Features

- **Each panel is set up on its own.** Choose categories and single sensors with check boxes; changes show at once.
- **Move and resize with the mouse.** Text and graphs scale with the panel, and everything is remembered.
- **Several monitors.** Keep Minimal on the main screen and Cards on the second one.
- **Colour warnings** for overheating and stopped fans.
- **Current per pin of the 12V-2x6 connector** on ASUS graphics cards that measure it.
- **Light on the system.** Only what is shown gets read. Reading stops while the PC is locked or the screen is off.
- **No fake zeros.** A sensor that cannot be read is hidden.

HWOverlay only reads sensors. It does not control fans, clocks or voltages.

## Installation

Download `HWOverlay-Setup-x.y.z.exe` from [Releases](https://github.com/StasEdward/HWOverlay/releases) and run it. You need Windows 11 x64; .NET is included in the installer.

The installer:

- puts the program in `C:\Program Files\HWOverlay`;
- if the [PawnIO](https://pawnio.eu) driver is missing, offers to download it from the project's official GitHub release and install it. The download is checked against a known SHA-256. The driver is how CPU and motherboard sensors are read; it was checked to work with Memory Integrity (HVCI) turned on;
- can turn on starting with Windows.

The installer is not signed, so Windows SmartScreen may warn about an unknown publisher: **More info** → **Run anyway**. Each release page lists the installer's checksum.

<details>
<summary>Build from source</summary>

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and the PawnIO driver:

```powershell
winget install --id namazso.PawnIO -e
git clone https://github.com/StasEdward/HWOverlay.git
cd HWOverlay
```

Then, in PowerShell **as administrator**, from the project folder:

```powershell
powershell -ExecutionPolicy Bypass -File tools\install.ps1
```

The script builds the program, installs it in `C:\Program Files\HWOverlay` and starts it. In this case, turn on starting with Windows from the tray menu.

</details>

<details>
<summary>Why administrator rights and a driver</summary>

Windows does not give CPU temperature and power, fan speeds or motherboard voltages to ordinary programs: they are read through a driver, which only an administrator can use. Without PawnIO the overlay still works, but shows only load, memory, network and the graphics card.

Starting with Windows is done through Task Scheduler, so there is no UAC prompt at every sign-in. It is offered only for a copy in `Program Files`, where ordinary programs cannot replace the file to gain administrator rights. The panel settings window runs without administrator rights.

</details>

<details>
<summary>Uninstall</summary>

1. **Installed apps** → HWOverlay → **Uninstall**. Starting with Windows is removed with the program.
2. Settings stay in `%AppData%\HWOverlay` and `%LocalAppData%\HWOverlay`; delete them by hand if you like.
3. PawnIO is uninstalled separately, in the same place. Make sure no other program uses it first.

If you installed with the script from source: in the tray menu clear **Start with Windows**, choose **Exit**, then delete `C:\Program Files\HWOverlay` and its Start menu shortcut.

</details>

## Usage

| Keys | Action |
|---|---|
| `Ctrl+Alt+1` | Show or hide Minimal |
| `Ctrl+Alt+2` | Show or hide Cards |
| `Ctrl+Alt+3` | Show or hide Full |
| `Ctrl+Alt+PgDn`, `Ctrl+Alt+PgUp` | Turn the pages of Full |
| `Ctrl+Alt+H` | Hide or bring back everything |
| `Ctrl+Alt+M` | Move and resize the panels |
| `Ctrl+Alt+P` | Open the panel settings |

The same commands are in the tray icon's menu. The keys can be changed in the settings file.

### Position and size

Press `Ctrl+Alt+M`: the panels get a blue frame. Drag a panel by its middle to move it, by an edge or corner to resize it. Press the keys again to finish. On Cards a side lays the cards out instead: pull it wider to put them side by side, up to one row, and narrower to stack them again; the corners resize.

### What to show

![Settings window: a tree of sensors with check boxes on the left, size and background opacity on the right](docs/images/settings.png)

`Ctrl+Alt+P` opens the settings window. For each panel, choose categories (CPU, each graphics card, motherboard, disks and more), and inside them ready-made values and any single sensors. On the Cards tab, right-click a value or a sensor and choose **Show as graph** to draw it as the graph of its card; a sensor of a category without a card, such as a motherboard temperature, gets a card of its own. **Text colour…** on the same tab sets the colour of the cards' text.

## Settings file

`%AppData%\HWOverlay\settings.json`. Changes apply as soon as the file is saved. If the file has an error, the previous settings stay in use and a message appears in the tray.

| Key | What it sets |
|---|---|
| `minimal`, `cards`, `full` | A panel: `enabled`, `monitor`, `x`, `y`, `scale` (0.5–3), `opacity` (0–1). Cards also takes `textColor`, such as `"#FFD000"`: the colour of all its text; warnings stay yellow and red, and `columns`: how many cards stand side by side |
| `minimalRows`, `cardsItems` | Categories and their order: `cpu`, `connector`, `board`, `ram`, `fan`, `net`; disks are `ssd` and `hdd` in Minimal, `disks` in Cards. Every graphics card is a category of its own, named by its id, such as `/gpu-nvidia/0`; `gpu` stands for every graphics card and `igpu` for every graphics built into the processor that is not listed by its id |
| `minimalSensors`, `cardsSensors` | The choice inside categories |
| `cardsGraphs` | The graph of a card, by category: `temp`, `load`, `clock` or `power` of `cpu` and of a graphics card, or any sensor id, e.g. `{ "/gpu-nvidia/0": "/gpu-nvidia/0/temperature/2" }`. Without it the card draws the temperature, or the load |
| `fullHidden` | What Full does not show |
| `thresholds` | When a value turns yellow (`warn`) and red (`critical`): `cpu`, `gpu` (every graphics card), `ssd`, `hdd` in °C, `pin` in amperes |
| `periods` | How often sensors are read, in seconds: `fast`, `board`, `storage` |
| `hotkeys` | Keys; an empty string turns one off |
| `sensorNames` | Your own names for sensors, by sensor id |
| `networkAdapter` | The network adapter to show; by default the busiest one |

## 12V-2x6 connector

The card shows the total current, power and the current of each of the six pins. It needs a graphics card with a current meter that LibreHardwareMonitorLib 0.9.6 knows: ASUS ROG Astral RTX 5090 OC, 5090 LC, 5090D OC, 5080 OC or Matrix RTX 5090. On other cards the card does not appear.

- **Red:** a pin carries 9.2 A or more.
- **Yellow:** a pin carries 8.7 A or more, or 1.5 times more or 2 times less than the average.

> [!WARNING]
> Current reading has been checked with test data only, not on a real card. Do not rely on the overlay as the only protection of the connector.

## Known limitations

- Exclusive full-screen games hide the overlay; windowed and borderless modes work. There is no FPS counter.
- Which motherboard sensors you get depends on whether LibreHardwareMonitor knows the board. Gigabyte Z790 UD AX, which it does not know, has its own table of names and multipliers here. Its voltages have not been compared with the BIOS yet and are marked with "?".
- An HDD that nothing is using is not read, so that it can spin down. Its last temperature is shown dimmed.

If something does not work, look at `%LocalAppData%\HWOverlay\log.txt`. `HWOverlay.Probe` lists every sensor the library can see.

## Development

```powershell
dotnet build
dotnet test
```

The whole interface can run on recorded sensor data, without the driver or administrator rights:

```powershell
dotnet src/HWOverlay.App/bin/Debug/net10.0-windows/HWOverlay.dll --demo tests/HWOverlay.Core.Tests/Fixtures/probe.json
```

| Project | Contents |
|---|---|
| `HWOverlay.Core` | Polling schedule, settings and panel content. No Win32 and no sensor library |
| `HWOverlay.Sensors` | LibreHardwareMonitor and Windows disk counters |
| `HWOverlay.App` | Transparent Win32 windows, Direct2D drawing, tray, hotkeys |
| `HWOverlay.Settings` | The panel settings window, a separate Windows Forms program |
| `HWOverlay.Probe` | Console check of the sensors |

`tools/measure.ps1` measures CPU and memory use of the running overlay.

`tools\build-installer.ps1 -Version 1.2.3` builds the installer; it needs [Inno Setup 6](https://jrsoftware.org/isinfo.php). On GitHub every commit is built and tested; a tag such as `v1.2.3` publishes a release with the installer:

```powershell
git tag v1.2.3
git push origin v1.2.3
```

## License

[MIT](LICENSE). The libraries the program uses come under their own terms: LibreHardwareMonitorLib under MPL-2.0, Vortice.Windows under MIT. PawnIO is not included and is installed under its own licence.

## Acknowledgements

- [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) (MPL-2.0): reading the sensors.
- [PawnIO](https://pawnio.eu): the hardware access driver. The installer downloads it from its official release and does not bundle it.
- [Vortice.Windows](https://github.com/amerkoleci/Vortice.Windows): Direct2D and DirectWrite for .NET.
- [Inno Setup](https://jrsoftware.org/isinfo.php): the installer.
