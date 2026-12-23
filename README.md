![Wattrunner: what your PC draws, costs and does. Windows dashboard and Wallpaper Engine wallpaper](docs/en/cover.png)

# WATTRUNNER

**English** · [Español](README.es.md)

A Windows dashboard that shows how much power your PC draws, in watts and in money, along with its temperatures, its fans and what each program uses. It can also run as a Wallpaper Engine wallpaper.

![PC tab with power, temperature history, processor, graphics card and programs](docs/en/pc.jpg)

*Screenshots show sample data.*

> **Test version.** Use it at your own risk. It does not install any driver. It only changes the fans, the graphics card limit, the power plan or the screen refresh rate if you pick a mode or a curve, and it puts everything back when it closes.

## What it does

- **Power:** watts at the wall, split by component and by program, and what they cost per day and per month at your rate.
- **Hardware:** usage, temperature and speed of the processor, graphics cards, memory, drives, fans, pump and power supply.
- **Modes:** Quiet, Normal and Max, one click away.
- **Fans:** curves for ASUS motherboards and NVIDIA graphics cards.
- **Games:** a play log with FPS, temperatures and energy use, a launcher and Steam news.
- **Internet:** speed, connection response and which programs use the network.
- **Home:** your lights, floor plan, cameras and thermometer from Home Assistant, which can also receive your PC's data.
- **Movies:** the latest from your Jellyfin, and YouTube.
- **Server:** the status of your Proxmox and its services, through Pulse.
- **Ads blocked** by your AdGuard Home.
- **And also:** music and volume, weather, WhatsApp, Telegram and Claude on the wallpaper, controller, mouse and headset battery, and a layout and colors you can change.

Available in English and Spanish. You only see the tabs you use.

![Games tab with the play log](docs/en/games.jpg)

![Settings page with the fan curves](docs/en/fans.jpg)

## Requirements

- Windows 10 or 11, 64-bit.
- .NET Framework 4.8 and WebView2. Windows 11 includes both, and Windows 10 almost always does. If WebView2 is missing, get it from [Microsoft](https://go.microsoft.com/fwlink/p/?LinkId=2124703) and run its installer as administrator, so that it is installed for the whole PC.
- For the wallpaper, [Wallpaper Engine](https://www.wallpaperengine.io).

**To see the processor temperature and the motherboard fans**, one of these must be running: Armoury Crate, iCUE, L-Connect, HWiNFO or AIDA64. Windows does not give those readings to a normal program. Without any of them, everything else still works.

## Install

1. Download the ZIP of the latest version from **Releases**.
2. Extract all of it to a permanent folder, such as `C:\Program Files\Wattrunner`. Only an administrator can change files there.
3. Open `Wattrunner.exe`. It is not signed, so Windows may warn you: choose "More info", then "Run anyway".
4. Accept the administrator prompt. It is needed for FPS, the temperature of some drives, network use per program and Armoury Crate. If you decline, it works without those readings.
5. Five short screens help you set it up. You can skip them.

**Wallpaper:** go to Settings, Wallpaper, and click **Install the wallpaper**. Then pick Wattrunner in Wallpaper Engine. Do not upload it to the Workshop: it contains a key that belongs to your PC.

**Update:** close Wattrunner (right-click its icon next to the clock, then Exit), extract the new version over the old one and open it. If it starts with Windows, turn that option off and on again in Settings, Startup. If you use the wallpaper, install it again. Your data is kept.

**Uninstall:** turn off starting with Windows, close it, and delete its folder, `C:\Program Files\Wattrunner` and `%LOCALAPPDATA%\Wattrunner`, which is where your data is stored.

## Using each part

Everything is set up in **Settings**, and nothing is applied until you click **Save settings**. PC is always there. Games and Internet can be turned off in Settings, Modules. **Movies, Home and Server appear on their own once you connect them.**

- [PC](#pc)
- [Games](#games)
- [Internet and AdGuard Home](#internet-and-adguard-home)
- [Movies: Jellyfin and YouTube](#movies-jellyfin-and-youtube)
- [Home: Home Assistant](#home-home-assistant)
- [Server: Proxmox through Pulse](#server-proxmox-through-pulse)
- [WhatsApp, Telegram and Claude](#whatsapp-telegram-and-claude)
- [Weather, electricity prices and look](#weather-electricity-prices-and-look)

### PC

Power use, history, processor, graphics cards, memory, drives, programs and sound.

- **Quiet, Normal and Max** are buttons in the Power use panel. What each one changes is set in Settings, Modes.
- **Fan curves** are in Settings, Fans. Pick Quiet curve, Balanced or Cool, or draw your own. **Find it** runs that fan at full speed for a few seconds.
- **Last 30 days** opens a calendar with the kWh and the cost of each day.
- **Move the panels** with the squares button next to Settings: drag, resize or remove them.
- **Rename a fan** by clicking its name.

### Games

A play log that fills itself in. Just play with Wattrunner running: sessions of 2 minutes or more are saved with their length, FPS, temperatures and electricity cost.

- **Click a game** to see its details: how the last session compares with earlier ones and, for Steam games, news and patches.
- **Launcher:** installed games appear on their own and open with one click. **Choose** adds programs or removes games.
- **If a game is missing:** Settings, Games, **Search my drives** or **Choose file…**
- **Guide** opens a website for that game. Set your own in Settings, Games. Otherwise it runs a web search.
- FPS needs administrator permission. Nothing is injected into the game.

### Internet and AdGuard Home

Current speed, response time of your router and of the Internet, which programs use the network, and a speed test with the **Measure** button.

- **To measure with Speedtest,** put `speedtest.exe`, the command-line version from [speedtest.net](https://www.speedtest.net/apps/cli), next to `Wattrunner.exe` and accept its license in Settings, Internet. Without it, Cloudflare is used.
- **To see the ads AdGuard Home blocks,** enter its address, user name and password in Settings, Internet. Wattrunner only reads.

### Movies: Jellyfin and YouTube

The latest movies and series added to your Jellyfin, their details and what you are halfway through. Click a poster to open it in Jellyfin.

1. In Settings, Movies, enter the address of your server, such as `http://server.local:8096`.
2. Click **Connect to Jellyfin**. A code appears.
3. In Jellyfin, open your profile, go to **Quick Connect** and enter the code. You never type a password into Wattrunner.

If it says Quick Connect is turned off, enable it in your Jellyfin server settings.

**YouTube** needs no server: turn it on in Settings, Modules, and open it with the YouTube button in this tab. On the wallpaper it plays inside the tab and keeps playing when you switch tabs.

### Home: Home Assistant

Your lights, a thermometer and your cameras. With a picture of your floor plan, the lights sit on top of it and you turn them on and off by clicking them.

1. In Home Assistant, open your profile, then Security, and create a **long-lived access token**.
2. In Settings, Home, enter the address and the token, then click **Read my devices**.
3. Add the lights or plugs, the cameras and the thermometer from the lists, and save.
4. **Floor plan, optional:** put the image in Home Assistant's `www` folder and choose it here. Each light can have its own image: the same plan with that light on.
5. In the Wattrunner window, open the Home tab, click **Place lights** and drag each one to its spot. Without a plan, lights show as a list.

Wattrunner only controls the lights and plugs you add. Cameras refresh every few seconds, and faster when you enlarge them. It is not live video.

**Your PC in Home Assistant:** turn on **Send this PC's power use and temperatures** in the same page. Every 30 seconds it sends power, energy, temperatures and usage, so you can use them in your dashboards and automations. Home Assistant cannot control the PC.

### Server: Proxmox through Pulse

CPU, memory, temperatures, drives and services of your Proxmox server. Whatever is failing shows first. Click a service to open its website.

1. You need [Pulse](https://github.com/rcourtman/Pulse) running and monitoring your Proxmox.
2. In Pulse settings, under API Access, create a token with only the `monitoring:read` permission.
3. In Settings, Server, enter the Pulse address and the token.
4. **Optional:** the website and display name of each service, and names for your drives.

With that permission, Wattrunner cannot change anything on the server.

### WhatsApp, Telegram and Claude

Their official websites, inside the PC tab of the wallpaper.

1. Pick which ones you want in Settings, Modules.
2. On the wallpaper, click **Show chats**. The first time, link your phone with the QR code, or sign in to Claude.
3. **Hide** covers them and **Enlarge** makes them bigger.

They are covered automatically when you lock the PC or leave it alone for 10 minutes. You can change that in Settings, Chats. From the window, they open in a separate large view.

### Weather, electricity prices and look

- **Weather:** enter your city in Settings, Weather. Click the temperature next to the clock for the forecast.
- **Electricity:** choose your tariff in Settings, Electricity tariff: a single price, time periods, hourly European market prices or the Spanish regulated tariff (PVPC). With hourly prices, History has a **Price** view with today and tomorrow.
- **Colors and language:** Settings, Appearance. There are ready-made themes and you can change every color.
- **Resting wallpaper:** after 10 minutes without use, the wallpaper shows only the time, the weather and what is playing. Change it in Settings, Wallpaper.

## What it can read and change

| Device | Read | Change |
|---|---|---|
| Processor | Usage, speed and watts. Temperature, with one of the programs above | Through the modes |
| NVIDIA graphics card | Everything | Power limit and fans |
| AMD or Intel graphics card | Whatever its driver provides | No |
| ASUS motherboard with Armoury Crate | Temperatures and fans | Fans, except the pump |
| Other motherboards | With HWiNFO, AIDA64 or iCUE | No |
| Corsair, Lian Li, NZXT and other USB devices | Fans, coolant and power supply, depending on the model | No: use their own program |

It has only been thoroughly tested on one kind of PC: Intel, NVIDIA and an ASUS motherboard. AMD, laptops and almost all USB devices have been tested with simulated readings. If something is missing on yours, please open an **issue**.

## Privacy

- No accounts, no usage statistics, and nothing is sent to the authors.
- Your data stays in `%LOCALAPPDATA%\Wattrunner`. The keys to your services are encrypted with your Windows user.
- It goes online only for what you use: weather, electricity prices, the speed test, Steam news and the websites you open. To measure your connection and warn you when it drops, it checks that 1.1.1.1 and 8.8.8.8 respond.
- WhatsApp, Telegram, Claude and YouTube are their official websites. Wattrunner does not read your messages.

The [manual](MANUAL.md#a-qué-se-conecta) (in Spanish) lists every connection.

## Build

You need Visual Studio, or its Build Tools, with the C# compiler and the Windows 10 or 11 SDK. The build downloads nothing and uses no third-party libraries.

```powershell
powershell -ExecutionPolicy Bypass -File .\compilar.ps1
```

The program ends up in `app\`. File names, comments and build messages are in Spanish.

| Folder or file | What it holds |
|---|---|
| `src\` | The engine, in C# |
| `ui\` | The interface, in HTML, CSS and JavaScript |
| `fondo\` | What is added for Wallpaper Engine |
| `tools\` | The icon and the check for missing English text |
| `compilar.ps1`, `publicar.ps1` | Build the program and the ZIP to share |

## More

- [Manual](MANUAL.md) (in Spanish): each tab, the settings and where each reading comes from.
- [Changelog](CAMBIOS.md) (in Spanish).
- [Credits](CREDITOS.md) (in Spanish): services and projects it relies on. All of the code is its own: no third-party libraries are included.

## Made with AI

Wattrunner was created with artificial intelligence: [Claude](https://claude.com/claude-code), by Anthropic, based on the ideas, decisions and testing of its author.

## License

Copyright © 2026 Wattrunner. Released under the [GPL-3.0](LICENSE): you may use, change and share it, and if you distribute your own version you must also provide its source code under the same license. It comes with no warranty.

Wattrunner is not affiliated with any of the brands it mentions.
