# Third-Party Inspirations, Compatibility & Licenses

MiniHUD is an independent Windows x64 application written from scratch in C# (WinForms / Win32 P/Invoke). It does **not** embed, copy, or redistribute source code, binaries, or proprietary fonts from third-party projects.

## 1. MangoHud (MIT License)
- **Repository:** https://github.com/flightlessmango/MangoHud
- **Relationship:** Inspiration for HUD layout, 99th/99.9th-percentile low FPS metrics, launcher blacklist concepts, and compatible `.conf` configuration import/export keys.
- **License:**

```text
MIT License

Copyright (c) 2020 flightlessmango

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## 2. MangoJuice (GPL-3.0)
- **Repository:** https://github.com/radiolamp/mangojuice
- **Relationship:** UI/UX inspiration for the top-tabbed configuration panel, live preview, and PCI GPU selector design. MiniHUD contains no Vala, GTK, CSS, or icon assets from MangoJuice.

## 3. Fonts & Runtime Libraries
- **Fonts:** MiniHUD uses standard Windows system fonts (`Cascadia Mono`, `Consolas`, `Segoe UI`, `Segoe MDL2 Assets`) at runtime and does not redistribute any third-party `.ttf`/`.otf` font files.
- **System / Driver APIs:** Runtime dynamic calls only to OS and vendor-installed libraries (`advapi32.dll`, `dxgi.dll`, `d3d11.dll`, `pdh.dll`, `gdi32.dll`, `opengl32.dll`, `atiadlxx.dll`, `nvml.dll`). No vendor SDK binaries are bundled.
