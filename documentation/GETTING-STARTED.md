# Getting Started

MFE is a Windows application for Mass Effect Legendary Edition. You'll need the game installed as MFE uses its meshes and textures. If you're setting it up for the first time, check the [requirements](../README.md#requirements) first.

1. Install the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) for Windows **x64** if you haven't already.
2. Download the ZIP from [GitHub Releases](https://github.com/AudemusN7/LEBioMorphFaceEditor/releases) or [Nexus Mods](https://www.nexusmods.com/masseffectlegendaryedition/mods/3477). Extract **MorphFaceEditor.exe** into a folder of your choice and run it.
3. On the welcome screen, click **Build Mesh/Texture Databases**.
4. Click **Rebuild** beside the game you'll be editing, or **Rebuild All** for all detected games. Once your game shows a green dot and **Ready**, close the database window to reach the editor.

The databases let MFE find the head meshes, textures and hair in your installed games and mods. Scanning leaves your game files alone. If you're only editing your LE2 Shepard, for example, you only need to scan LE2.

This can be skipped with **Not Now**, but some asset choices and workflows won't be available. The window can always be reopened with **Mesh/Texture Databases** at the top of the editor. If mods are added or removed later, **Rescan Mods** can be used to update an existing database.

If the scan missed a particular mesh or texture, you can [add it manually](MATERIALS-TEXTURES-AND-ATTACHMENTS.md#adding-a-missing-texture-or-mesh).

![First-run welcome screen with Build Mesh/Texture Databases](images/first-run-welcome.png)

![Mesh/Texture Databases after a scan, with LE1, LE2 and LE3 all showing Ready](images/mesh-texture-databases.png)

## Settings

Open **File → Settings** to change the editor's appearance, language and game directory.

- Choose a **Language**, then restart MFE for the change to take effect.
- **Theme** starts on **Mass Effect (Default)** for a fresh install. You can also choose **Cerberus**, **Systems Alliance**, **Dark** or **Light**. If you'd rather make it more dynamic, **Game Adaptive** switches to Mass Effect for LE1, Cerberus for LE2 and Systems Alliance for LE3.
- Click the swatch beside **Accent Colour** or **Highlight Colour** to customise the current theme. Pick a colour on the wheel and adjust the brightness, or type a six-digit HEX value. **Apply** keeps the change. To get the original colour back, click **Reset**, then **Apply**. Each preset remembers its own colours, including when Game Adaptive switches between them.
- Untick **Mass Effect Fonts** if you prefer a more stock Windows font. You can do this with any theme.
- Under **Game Paths**, use **Browse** or enter the Mass Effect Legendary Edition folder if MFE hasn't found the right installation. Choose the main folder containing `Game\Launcher\MassEffectLauncher.exe`. A browsed path is applied immediately; a typed path is applied when you press Enter, click away or close Settings.

If you change to another installation, rebuild the databases for the games you use through **Mesh/Texture Databases**. The previous installation's automatically found assets won't be used with the new game directory.

![Settings with the default Mass Effect theme, accent and highlight colours, font option, game directory and troubleshooting tools](images/settings.png)

## Updates

MFE checks GitHub for a newer release when it starts. If one is available, click **Update Available** in the status bar to open its release page and download the ZIP. Close MFE, then replace **MorphFaceEditor.exe** with the new copy. If your old version came with separate DLLs, extract the new EXE into a fresh folder.

## Where's my Shepard?

On PC, you'll usually find your saves in `Documents\BioWare\Mass Effect Legendary Edition\Save`. Open **ME1**, **ME2** or **ME3** depending on which game you're playing. Each career has its own folder inside.

Open the folder for the career you want to edit, then pick the `.pcsav` you intend to load next time you play. You can drag that file onto MFE or open it through **File → Open File** (Ctrl+O).

Your face should load straight into the preview. If you're playing as default Shepard, MFE will offer to create a [new custom face](PLAYER-FACES.md#edit-shepard-in-a-career-save) for you. You can [skip ahead to the controls](#make-a-few-changes) if that's all you came here for.

## Which files can be opened

If you've downloaded a headmorph or a preset, you can open that through **File → Open File** too. Here's what each file contains.

| File | What it can be used for |
| --- | --- |
| **PCSAV** (`.pcsav`) | Your Legendary Edition PC save. Open this to edit Shepard directly. |
| **TSE / MFE full headmorph** (`.ron`) | A headmorph previously exported from Trilogy Save Editor or Morph Face Editor. It can be edited on its own or imported onto a Shepard in an open save. |
| **TSE material preset** (`.ron`) | Material settings used with custom head meshes. Open it on a generic head for preview, or apply it to a custom mesh with compatible Human materials. |
| **MFE morph or material preset** (`.ron`) | Just the face shape sliders or just the appearance settings. You can apply either to a compatible face. |
| **Gibbed headmorph** (`.me2headmorph`, `.me3headmorph`) | A headmorph previously exported from the legacy ME2/ME3 Gibbed save editors. These can be imported for LE2 and LE3, respectively. |
| **PCC** (`.pcc`) | A game package containing NPC faces. Those faces can be edited and saved directly in the package or exported to another file. |
| **Head mesh** (`.gltf`, `.glb`, `.psk`, `.pskx`) | Recognised [Shepard heads](PLAYER-FACES.md#import-a-sculpted-player-head) open in the Player workspace. For other meshes, use the [Custom Mesh Workspace](CUSTOM-MESHES.md) to assign materials, preview the result and export a PCC or material preset. |

For NPC work, the mod page also has **Global Morphs** packages, with every face from each game collected into one file. These are opened just like any other PCC containing faces.

A new blank face can also be created through **File → New Player Morph** or **File → New NPC Morph**.

## Find your way around

The editor has three main panes:

- **Face Browser**, on the left: the faces available in the open file. In a PCC, a face is selected here and opened with **Load Selected Face**. A PCSAV's head is loaded automatically. Right click on a face to see various options.
- **Live Preview**, in the middle: the face as it currently looks, with camera controls around it.
- **Face Editor**, on the right: the controls used to change its shape and appearance.

The dividers between these areas can be dragged if a bit more room is needed. There are also additional controls above the preview for material mode and various other toggles, with lighting presets at the upper-left of the preview.

![Shepard career save with the Face Browser on the left, preview in the middle and Face Editor on the right](images/player-workspace.png)

## Make a few changes

Most face editing is handled in the **Features** tab. The controls are grouped by area of the face. Within each group you'll find the morph sliders that change the shape first, followed by material sliders that control things like makeup strength, texture blending and how the skin reflects light. Colours and textures come after those.

### Face shape

For example, on the Shepard above, select **Features → Head** and drag **Face Thin** to the right. Click **Front** to see how much the cheeks have changed, then **¾ View** to check the shape from an angle. If you preferred the face you started with, **Ctrl+Z** undoes the whole drag.

The **Bones** tab is for advanced editing and can be left alone while you're getting familiar with MFE.

### Colours and materials

For a first go, open **Features → Eyes** and scroll down to **Iris Colour**. Click **Edit** beside the colour, pick something gloriously unsubtle and have a look at the preview. **Apply** keeps it and **Cancel** puts it back.

### Textures

The **Textures** sections contain choices for the relevant part of the face. A different texture can change skin detail, makeup or other surface features, depending on the slot. More choices can be found once the game's database has been built, and you can search for the texture itself manually.

### Hair and accessories

Open **Features** and look under **Hair / Accessory Meshes** to change the hairstyle or accessory. For human faces, the **Hair** category below the selectors brings together the shape, colour and texture controls available for that face and hairstyle.

Choose the hair mesh before adjusting its texture. Changing the hair mesh clears the previous hair texture override, so the replacement can use its own texture; the change can be undone. The **Hair / Accessory** checkbox above the preview only controls whether attachments are shown there; the selected hair isn't removed when it's unticked.

### Undo and randomisation

Changes can be stepped back with **Undo** or **Ctrl+Z**, and restored with **Redo** or **Ctrl+Y**.

With **Randomise**, new combinations of face shapes and materials can be tried. Morph and material randomisation can be enabled separately, and their strengths adjusted. **Cursed Mode** can be enabled when you fancy generating man-made horrors beyond our comprehension.

The controls and randomisation category locks are covered in more detail in [Editing Faces](EDITING-FACES.md).

## Check the preview

| Control | Action |
| --- | --- |
| Left mouse drag | Rotate the head. |
| Middle mouse drag | Move the head. |
| Mouse wheel or right mouse drag | Zoom in/out. |
| **Front**, **¾ View** or **Side** | Snaps the view to a preset. |

The lighting preset icons at the upper-left of the preview can be used to check the face under different conditions. **Studio** (the default) is a useful starting point for judging colours. Other visual options, including **Post Processing** and **Wireframe**, are explained in [Editing Faces](EDITING-FACES.md).

In LE2 and LE3 you can also [preview Shepard's Renegade scars](PLAYER-FACES.md#preview-renegade-scars) using the blue and red bar on the right.

These settings only affect the preview. It's worth checking your changes in game once you've saved them.

## Save the result

If you've opened a `.pcsav`, **File → Save File** (Ctrl+S) writes your changes back to that save. **File → Save As** (Ctrl+Shift+S) makes a separate copy and switches MFE over to it. Load the edited save in game to see your handiwork.

An exported headmorph is a separate file. For it to appear on Shepard, it still needs to be imported into a save. The steps for direct save editing, RON imports and Gibbed imports are covered in [Player Faces](PLAYER-FACES.md).

[Back to the documentation](../README.md#documentation)
