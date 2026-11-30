# Tahoe Control Center for Windows 11 & MyDockFinder

A native **macOS Tahoe "Liquid Glass" Control Center** replacement for **Windows 11**, designed to integrate seamlessly into **MyDockFinder**'s top menu bar (`MyFinder`) without patching or modifying any signed MyDockFinder binaries.

<p align="center">
  <img src="docs/preview_dark.png" alt="Dark Mode Preview" width="320" />
  &nbsp;&nbsp;&nbsp;
  <img src="docs/preview_light.png" alt="Light Mode Preview" width="320" />
</p>

*[Leia em Português abaixo](#em-português)*

---

## Features

- **Real-Time Liquid Glass:** Powered by `Windows.UI.Composition` `HostBackdropBrush` + Direct2D effects (`Blur = 0`, `Saturation = 200%`, `Light Opacity = 0%`, `Dark Opacity = 20%` by default).
- **Live Glass Customizer:** Right-click the tray/MyFinder icon → **Customize Glass & Blur...** to tweak Blur (`0–100`), Saturation (`0–250%`), and Light/Dark glass opacity live with theme preview.
- **Adaptive MyFinder Tray Icon:** Samples the top bar brightness every 500 ms so the icon automatically switches between white and dark ink alongside MyFinder.
- **Hybrid Network Card (Wi-Fi & Ethernet):**
  - Auto-detects your active adapter.
  - **Wi-Fi:** Shows Wi-Fi icon + connected SSID; click the pill to view connection info, scan nearby Wi-Fi networks, switch networks, or enter a password inline; click the inner circle badge to enable/disable the adapter.
  - **Ethernet:** Shows adapter status, link speed (`Mbps`), network profile (`Private` / `Public`), `IPv4`, `IPv6` (click to copy), toggle button, and shortcut to Windows Network Settings.
- **Bluetooth Control:** Quick radio toggle via inner icon badge, plus paired device list with battery percentage and connect/disconnect actions for audio devices.
- **Display Brightness & Input Switching (DDC/CI + WMI):** Adjust external monitor or laptop brightness with thumb-less Tahoe capsule sliders, plus switch external monitor inputs (`DisplayPort`, `HDMI`, `USB-C`) via DDC/CI.
- **Sound & Audio Routing:** Master volume capsule slider, mute toggle, and AirPlay-style output/input device switcher showing active Windows endpoints.
- **Media Player (`2×2`):** Live album artwork, track/artist info, and playback controls via Windows Global System Media Transport Controls (Spotify, Apple Music, browsers, etc.).
- **Screen Mirroring (`Win+P` Style):** Quick inline switcher between PC Screen Only, Duplicate, Extend, and Second Screen Only.
- **Focus & Instant Dark/Light Mode:** Toggle Windows Focus / Do Not Disturb and Windows Dark/Light Mode instantaneously.
- **Drag-and-Drop Layout Reordering:** Click **Edit Controls** to drag and reorder tiles; persisted automatically in `layout.json`.
- **Portable or `%LocalAppData%` + 1-Click MyDockFinder Integration:** Right-click menu includes **Integrate with MyDockFinder**, **Restore MyDockFinder Control Center**, **Install to `%LocalAppData%`**, and **Install Auto-Start (Admin)**.

---

## Download & Installation

Download a ZIP from the **[Releases](../../releases)** page:

1. **`TahoeControlCenter-v*-win-x64-Standalone.zip` (Recommended)** — Includes the .NET 9 runtime; extract anywhere and run `TahoeControlCenter.exe`.
2. **`TahoeControlCenter-v*-win-x64-FrameworkDependent.zip` (Lite)** — Much smaller download (~6 MB); requires [.NET 9 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/9.0) installed on Windows.

### Quick Setup

1. Extract the ZIP to any permanent folder (e.g., `D:\Apps\TahoeControlCenter`) **or** run it and right-click the tray icon → **Install to `%LocalAppData%`** if you prefer a standard install.
2. Right-click the tray icon → **Integrate with MyDockFinder** (automatically locates `config.ini`, creates `config.ini.bak`, sets `systemcontrol=0`, and registers the icon in MyFinder & systray).
3. Restart **MyDockFinder**.
4. *(Optional)* Right-click the tray icon → **Install Auto-Start (Admin)** so adapter toggling and elevated window detection work seamlessly on Windows startup.

> Shortcut: You can also toggle the Control Center anytime with **`Win + Alt + C`**.

---

## Build from Source

Requires **.NET 9 SDK** on Windows 10/11:

```powershell
# Portable framework-dependent build
dotnet publish src/TahoeControlCenter.csproj -c Release -r win-x64 --self-contained false -o out/lite

# Standalone self-contained single-file build
dotnet publish src/TahoeControlCenter.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o out/standalone
```

---

## Em Português

Central de Controle estilo **macOS Tahoe (Liquid Glass)** para **Windows 11**, feita para substituir o painel padrão do **MyDockFinder** sem alterar executáveis assinados do MyDockFinder.

- **Vidro Líquido em Tempo Real:** Desfoque `0`, Saturação `200%`, Opacidade Claro `0%`, Opacidade Escuro `20%` por padrão, ajustáveis ao vivo em **Clique direito → Personalizar Vidro e Blur...**.
- **Rede Híbrida (Wi-Fi e Cabo):** Detecta automaticamente se você usa Wi-Fi (exibe SSID, força do sinal, redes próximas e campo de senha inline) ou Ethernet (velocidade do link, perfil Público/Privado, IPv4/IPv6 copiáveis e botão ligar/desligar na bola do ícone).
- **Portável ou Instalável:** Salva `layout.json` na própria pasta por padrão, com opções no menu de clique direito para **Integrar ao MyDockFinder**, **Restaurar Central Original**, **Instalar em `%LocalAppData%`** e **Instalar Início Automático (Admin)**.

---

## License

[MIT License](LICENSE)
