# Triptych

**A Windows 11 wallpaper manager for a portrait, a landscape and an ultrawide display.** Start with a picture per screen, split a screen into independent areas, or span one continuous scene across several monitors. Every photo comes from a file you choose and save yourself.

The first launch shows the existing desktop. Nothing changes until you click **Apply**. A picture stays put until you replace it. Triptych can close completely after applying a static profile.

[Open the layout preview](docs/layout-preview.html) locally with sample illustrations or your own files. Select **Mixed**, move the divider on the HP, then drag the panorama on either landscape screen. This prototype keeps edits in memory. The [native Windows app](README.md) implements milestones 1 through 4, including saved profiles and applying wallpapers.

## The desk

This is the reference layout used for testing. The editor reads the active layout from Windows each time it opens.

| Position | Display | Size in pixels | Top left | Suggested browser shortcut |
| --- | --- | ---: | ---: | --- |
| Left · 3 | HP 24mh | 1080 × 1920 | −1080, −348 | [r/Verticalwallpapers](https://www.reddit.com/r/Verticalwallpapers/) |
| Center · 1 · primary | Acer XB240H A | 1920 × 1080 | 0, 0 | [r/wallpaper](https://www.reddit.com/r/wallpaper/) |
| Right · 2 | Z301C | 2560 × 1080 | 1920, 0 | [r/WidescreenWallpaper](https://www.reddit.com/r/WidescreenWallpaper/) |

Draw each display at the same scale. The HP extends 348 pixels above and 492 below the two horizontal displays. **Identify** briefly labels the real screens. Use the device identity to remember a choice, since the numbers and left-to-right order can change.

## Four layouts in the first release

| Layout | Example on this desk | What you can edit |
| --- | --- | --- |
| Independent | One photo on each screen | Three separate crops and dim levels |
| Split | Divide the Z301C at x = 1280 | Two 1280 × 1080 photos on the right, plus the other two screens |
| Span | Link the Acer and Z301C | Frame one 4480 × 1080 panorama once. Leave the HP independent. |
| Mixed | Split the HP horizontally at y = 960 and span the other two | Two 1080 × 960 photos on the HP and one panorama on the right |

**Split and merge.** Select a screen or region, choose a horizontal or vertical cut, then drag the divider or enter a pixel coordinate relative to that region. Show the resulting pixel sizes and reject cuts that leave an empty side. Start both regions with the same photo. Dragging a divider adjusts both neighbors. Add an optional separator with width and color, drawn inside the screen. **Merge** removes a shared cut and rejoins its two regions. Preview which photo to keep before applying. A reset affects only the chosen screen.

**Span and unlink.** Select two or more adjacent screens with Ctrl-click or selection checkboxes. **Span** asks which photo to use, then gives the selection one shared crop, zoom and dim level. Dragging on either screen moves the same picture. **Unlink** restores the previous independent photos and splits. A screen can belong to only one span at a time.

**Span all three** uses a 5560 × 1920 bounding rectangle. Show hatching over the empty space above and below screens 1 and 2, so a face or horizon can be positioned away from hidden areas. Preserve the original vertical offsets. The right edge of one display must meet the left edge of its neighbor at the same source coordinate. Start with zero bezel compensation.

## A first session

1. **Find a photo.** Select a screen and open its saved community shortcut in your regular browser. Try [r/LandscapePhotography](https://www.reddit.com/r/LandscapePhotography/) for individual shots or [r/multiwall](https://www.reddit.com/r/multiwall/) for panoramas. Pick a picture you have permission to use and save the full-size file yourself.
2. **Choose a screen.** Click the Z301C in the map, then **Choose photo**, or drop a saved picture directly onto the right screen. Only its preview changes. Optionally attach the original post link to find the photographer later.
3. **Frame the shot.** Start with **Fill**. Drag the picture to move the horizon or use the arrow keys for fine adjustment. **Fit** places the whole photo inside the selected rectangle against a matte. For spans, the map still shows which parts fall outside physical displays. Reset returns to the centered crop. The source file stays untouched.
4. **Finish the set.** Click the HP and the Acer to choose their pictures, or select the Acer and Z301C together and choose **Span**. Each selection keeps its edits as you switch. **Apply** lists the changed screens. Allow applying just the selected monitor or span while keeping the other drafts. **Discard** restores the preview. **Undo** restores the previous applied set.
5. **Save as a profile.** Name the set, for example *Weekend*. Save the photo choices, framing, dividers, linked displays and previous independent settings. Loading a profile opens a preview, so browsing profiles never changes the desktop.

**Only hand-picked photos belong in the library.** Add a community by entering its name or pasting a link. A post URL becomes a bookmark you can associate with a file. Shortcuts launch the browser only on request. The app never signs in to Reddit, fetches posts or remote thumbnails, or watches Downloads. All editing and applying works offline.

**Find the best fit among your saved pictures.** Show only the files you added. For the selected region, let the user sort by how much of each photo will be visible at Fill, with photos that need enlargement last. Recalculate when the divider moves. This makes the same collection useful for both the tall HP and a wide panorama.

## What the editor shows

Keep the display map visible above one panel for the selected screen, region or span. Put the profile picker and **Save as** above the map. Show **Split**, **Merge**, **Span** or **Unlink** where relevant. Keep **Undo**, **Discard** and **Apply** within reach. Use the dark Windows styling and clear selection outline from MultiWall, with the actual photo visible inside each screen.

| Setting | Behavior |
| --- | --- |
| Photo | Choose a local JPEG, PNG or supported WebP, replace it, or reuse a previous selection. Show the filename, original dimensions and optional link back to the post. |
| Framing | Fill, Fit, focal point, zoom and reset. Show how much of the image survives the crop. Warn when enlargement is needed. |
| Appearance | Adjustable dimming on the selected screen. Keep brightness changes out of the original file. |
| Profile | Save, duplicate, rename and load. A missing file gets **Locate** or **Keep current**. Never silently substitute a different image. |

### Why show the crop before applying?

A 3840 × 2160 photo is large enough for each display individually. With centered Fill and no extra zoom, the HP shows only the middle **1215 × 2160** of the original, about **32%** of the scene. The Acer shows **100%**. The Z301C shows **3840 × 1620**, or **75%**. A person near the edge can disappear on the HP even though the file has plenty of pixels. Show the crop on the original alongside a live view of the result when adjusting framing.

That same photo needs about **17% enlargement** to fill the Acer and Z301C together and loses over half its height. Warn before applying. A picture at least **4480 × 1080** with a similarly wide composition is a better starting point for this pair.

## Build sequence

| Milestone | Deliverable | Check before proceeding |
| --- | --- | --- |
| 1 · Detect and target | Read the active Windows layout, draw it to scale, identify displays, and apply one local picture to a chosen display. | Change only the HP and restore it. Confirm the other two pictures and Windows positioning are unchanged. |
| 2 · Frame and apply | Give each display an independent draft, native-size rendering, crop and dim controls, batch apply and undo. | Use the same 4K test picture on all three. Match the crops above, including a rotated phone photo after orientation correction. |
| 3 · Split and span | Add horizontal and vertical dividers, merge, linked crops, unlink, mixed layouts and a preview of hidden areas. | Pass every layout above. Check a continuous grid across the two landscape displays and then all three, with no duplicated or skipped columns. |
| 4 · Remember the desk | Add profiles, local photo history, optional source bookmarks, missing-file repair and reconnect handling. | Restart offline, load a profile with a span member disconnected, reconnect it and verify that no choice moved to another screen. |
| 5 · Optional rotation | Allow a slideshow only for explicitly selected photos. Let the user choose a folder, review its contents, then add the checked files. | Pin the Acer, rotate the other two independently and add a new file to the folder. It stays out until selected. |

**Version one includes milestones 1–4.** Rotation comes later and is off by default. While enabled, expose interval, shuffle, previous, next and pause per region or span. Offer a shared timer separately from sharing photo choices. Avoid simultaneous duplicates when the selection allows. Keep a tray process only while needed, with optional sign-in launch and fullscreen pause.

## Windows implementation

- **Desktop shell.** Use C# and [WPF](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/overview/) on a supported .NET LTS release. Keep display discovery, crop calculations and wallpaper application separate from the editor. One per-user app is sufficient. No account, backend or background service is required.
- **Input files.** Decode locally and validate the image before replacing any selection. Check for the [Windows WebP decoder](https://learn.microsoft.com/en-us/windows/win32/wic/native-wic-codecs) at runtime. If unavailable, offer a clear explanation and suggest a JPEG or PNG copy. Treat source links as browser-only HTTPS bookmarks.
- **Display mapping.** Enumerate [Windows wallpaper monitor IDs](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-idesktopwallpaper-getmonitordevicepathat). Keep only active [monitor rectangles](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-idesktopwallpaper-getmonitorrect). Translate the minimum X and Y to the map origin. Preserve pixel sizes under mixed Windows scaling. Recheck the layout before applying. Retain absent assignments and ask for a match if a device identity changes ambiguously.
- **Layout model.** A profile maps each display to a tree of horizontal or vertical splits. Store each cut as a proportion. Round a shared edge once so the two child rectangles tile the parent exactly. Each leaf references a photo and its framing settings. A span shares one set of settings across member displays and retains their previous trees for unlinking. If a member disappears, pause the whole span and leave its remaining screens unchanged until the user reconnects or revises it.
- **Compositing.** For a split, draw the leaves and separators into one output for that monitor. For a span, place the photo once in the union’s bounding rectangle, then extract one exact-size slice per monitor using its desktop offset. For the full desk those slice origins are (0, 0), (1080, 348) and (3000, 348). For just the two landscape monitors the origins are (0, 0) and (1920, 0). Avoid a separate scale operation on each slice.
- **Rendering.** Use [WPF imaging](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/graphics-multimedia/imaging-overview) to normalize orientation before cropping. For Fill use the larger of the width and height scale factors, for Fit the smaller. Use the same normalized crop and effect settings for a reduced preview and the final native-resolution image. Render to a new, versioned local file per target.
- **Applying.** Windows [wallpaper positioning](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-idesktopwallpaper-setposition) is shared. Bake each framing choice into its output and call [SetWallpaper](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-idesktopwallpaper-setwallpaper) with an explicit monitor ID and absolute path. Avoid global positioning changes. If an existing span or Windows slideshow conflicts, explain the impact and ask the user to switch to Picture before proceeding.
- **Failure recovery.** Capture [the previous picture per monitor](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-idesktopwallpaper-getwallpaper) and prepare every requested output before the first write. Apply sequentially. If a write fails, restore the changed screens where possible and report any that still need attention. Keep the current and previous outputs available across restarts. Never replace a missing photo with a blank wallpaper.
- **Storage.** Store versioned profile data and generated images under `%LOCALAPPDATA%\Triptych`. Reference originals in place. Store selected file paths, optional source links, assignments, framing, appearance and opt-in rotation settings. Removing a photo from Triptych leaves the original on disk. Clean up generated files only after they are no longer used by Windows, a pending change or Undo.

## Release checks

- With networking disabled, select three different files, apply, exit the app and confirm the desktop persists. Open a bookmark only through an explicit click.
- Change the center image while drafts exist on other displays. Confirm that the apply action names its targets and the result matches that list.
- Split an odd-width region, move the divider, merge it and undo. Check that there are no seams, overlaps or missing pixels. Unlink a panorama and verify the earlier photos and splits return.
- Exercise mixed scaling, a new primary display, sleep and wake, reconnecting a screen and identical monitor names. No assignment should silently move.
- Test a corrupt file, a moved photo, a read-only original and a failed second Windows write. Preserve usable wallpapers and give a specific recovery action.
- Complete selection, positioning, applying and undoing with the keyboard. Identify the selected monitor by name and number as well as color.
