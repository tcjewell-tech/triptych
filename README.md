<img src="assets/icon.svg" width="48" height="48" alt="" align="left">

# Triptych

**Give each monitor its own photo, split a screen into regions, or stretch a single panorama across your desk.**

<br clear="left">

Triptych is a native Windows 11 wallpaper editor built with C#, WPF and .NET 10. It reads your display arrangement from Windows. You can preview a layout, save it as a profile and close the app after applying it.

![Triptych showing a split portrait screen beside two landscape monitors sharing a 4480 × 1080 panorama](assets/editor.png)

The **Mixed** preset splits the portrait monitor and links the two landscape monitors. The screenshot uses sample illustrations. Your first launch shows your own desktop.

## Features

- See connected monitors and their physical layout on a single map.
- Choose and frame an individual photo on each display.
- Split monitors into nested regions. Set the divider in pixels, add a separator, or merge regions.
- Span one panorama across adjacent monitors. The image is aligned and cropped at the actual screen boundaries. Unlink a span to restore the previous photos and splits.
- Mix split regions and panoramas in the same layout.
- Tune Fill or Fit, crop position, zoom, dimming and the background color.
- Save, load, rename and duplicate profiles.
- Browse Discover for artwork that suits a display, a split region or a panorama.
- Add selected files to a local photo library, filter by name and sort for fit.
- Open community links in your browser and keep an optional link to the original photo.
- Apply all changed screens or just the selected screen. Undo the last application, including across restarts.

Only photos you select appear in the library. All editing works offline. Triptych never signs into Reddit or scans your Downloads folder. It goes online only when you search the museums or select **Use this artwork**.

## Discover

![Discover showing an artwork preview and gallery list](assets/discover.png)

The [black hole thumbnail](https://www.eso.org/public/images/eso1907a/) is cropped from an image by EHT Collaboration, [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). See [all artwork credits](docs/discover.md#artwork-credits).

**Discover** features [12 galleries and 18 hand-picked works](docs/discover.md). Browse the previews offline, search for an artist, or select a gallery for its browser links. The resolution menu filters the included artwork. Type a search and press **Enter** to search the open collections of The Met and the Cleveland Museum of Art. The other full collections are available on the galleries’ websites.

1. Pick a display, split region or span. **Preview crop** shows the centered Fill crop on the actual monitor rectangles. You can try a span before linking the screens.
2. Use **Save link** or the star to keep a bookmark in **Saved links** and **Sources**. **View artwork** and **Open gallery** open your browser.
3. Select **Use this artwork** to download the picture and open it in the editor. Triptych suggests a file size for your screen and warns you above 10 MB. For a picture from another site, save it yourself and select **Choose saved photo…** or **Span with saved photo…**. Only **Apply** changes the desktop.

## Build

On Windows 11 x64, install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and run these commands in PowerShell from the repository root.

```powershell
dotnet restore Triptych.slnx
dotnet build Triptych.slnx -c Release
dotnet run --project src/Triptych/Triptych.csproj -c Release
```

Triptych reads your current display layout when it starts. Draft changes appear in the editor and leave the desktop alone until you select **Apply**.

### Publish a standalone executable

```powershell
dotnet publish src/Triptych/Triptych.csproj -c Release -p:PublishProfile=Portable -o dist
.\dist\Triptych.exe
```

The resulting `dist\Triptych.exe` is an unsigned, self-contained Windows x64 executable. It runs without a separate .NET installation.

## Tests

The test suite exercises the editor and renders real PNGs against a simulated desktop. It covers crop coordinates, panorama seams, split regions, profiles, changing displays and recovery after failed writes. Discover tests use the bundled artwork and capture outgoing link requests in memory without opening a browser. Artwork downloads are answered in memory too.

```powershell
dotnet run --project tests/Triptych.Tests -c Release
```

Add `-- --windows` to also read the active monitor layout and open the editor offscreen. This check reports each monitor, resolution and desktop position. It does not change the wallpaper. Add `-- --online` to download every file in the catalog, compare it with its listed size, and run one real search per museum. This check downloads about 700 MB.

```powershell
dotnet run --project tests/Triptych.Tests -c Release -- --windows
```

## Use

1. Choose a display or region on the map.
2. Click **Choose photo** or drop a locally saved image onto a display.
3. Drag inside a display to frame the image. Use the arrow keys for small adjustments. **Fill**, **Fit**, **Zoom** and **Dim** update the preview.
4. Use **Split vertically** or **Split horizontally** to divide the selected region. Drag the divider or enter a pixel position. Select it and choose **Merge** to join its regions.
5. Select adjacent displays with Ctrl-click, then **Span displays** to preview a panorama. Use **Unlink** to restore their previous independent layouts.
6. Choose **Save as…** to keep a profile. Choose **Apply** when the preview is ready to set the desktop wallpaper.

Use the arrow beside **Apply** to change only the selected display or linked group. **Discard** clears edits in the preview. **Undo apply** restores the last wallpaper change, even after a restart.

| Shortcut | Action |
| --- | --- |
| Ctrl+1, Ctrl+2 | Switch to Editor or Discover |
| Ctrl+F | Focus the search box in Discover |
| Enter in the search box | Search The Met and the Cleveland Museum of Art |
| Ctrl+O, Ctrl+L | Choose a photo or open the library |
| Ctrl+S, Ctrl+Shift+S | Save the profile or save a new copy |
| Arrow keys, Shift+Arrow | Pan the selected photo by 4 or 40 pixels while the map has focus |
| F5 | Refresh displays and local photos |
| Ctrl+Enter | Apply all changes in the editor |

### Photo sources

**Sources** opens a shortcut in your browser on request. Try r/Verticalwallpapers for a portrait display, r/WidescreenWallpaper for an ultrawide, or r/multiwall for a panorama. You can add a community or HTTPS link and set a favorite per monitor or span. Save a photo yourself, choose the local file, and optionally attach its original post link from the library.

### Local data

Triptych saves profiles, local paths, optional links and recovery information in `%LOCALAPPDATA%\Triptych\workspace.json`. It creates native-size files in the adjacent `Wallpapers` directory and keeps pictures from Discover in `Artwork`. Leave these files in place while Windows, a profile or Undo uses them. Removing a library entry does not delete the original.

### Windows positioning

Windows exposes an existing Span or slideshow as a system-wide setting. Select Picture and Fill under Windows Background settings before applying per-screen wallpapers if either setting is active.

## Layout preview

Open the [interactive prototype](docs/layout-preview.html) locally in a browser to try separate monitors, splits and spans with sample illustrations or a local photo. It changes no Windows desktop settings.

## Project structure

- [Windows app](src/Triptych) with the editor, imaging and Windows integration
- [Test suite](tests/Triptych.Tests) with synthetic images and a simulated desktop
- [Product plan](PLAN.md) with reference layouts, implementation notes and release checks

## Current limits

- Windows 11 x64 only.
- Photos must be available as local files. Formats that Windows cannot decode need to be saved as JPEG or PNG before importing.
- Profiles reference the original files in place. If you move or delete a photo, locate the new file before applying it.
- Wallpaper rotation, automatic online feeds, downloads, accounts and cloud synchronization are not included.
