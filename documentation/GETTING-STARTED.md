# Getting Started

MFE is a Windows application for Mass Effect Legendary Edition. You'll need the game installed as MFE uses its meshes and textures. If you're setting it up for the first time, check the [requirements](../README.md#requirements) first.

1. Extract the complete MFE download from GitHub or Nexus into a folder. Keep the files together.
2. Run **MorphFaceEditor.exe**.
3. On the welcome screen, click **Build Mesh/Texture Databases**.
4. Click **Rebuild** beside the game you'll be editing, or **Rebuild All** for all detected games. Once the scan finishes, close the database window to reach the editor.

The databases let MFE find the head meshes, textures and hair in your installed games and mods. Scanning leaves your game files alone. If you're only editing your LE2 Shepard, for example, you only need to scan LE2.

This can be skipped with **Not Now**, but some asset choices and workflows won't be available. The window can always be reopened with **Mesh/Texture Databases** at the top of the editor. If mods are added or removed later, **Rescan Mods** can be used to update an existing database.

If the scan missed a particular mesh or texture, you can [add it manually](MATERIALS-TEXTURES-AND-ATTACHMENTS.md#adding-a-missing-texture-or-mesh).

![First-run welcome screen with Build Mesh/Texture Databases](images/first-run-welcome.png)

![Mesh/Texture Databases with Rebuild, Rescan Mods and Add Custom Asset](images/mesh-texture-databases.png)

## Settings

Open **File → Settings** to change the editor's appearance, language and game directory.

- Choose a **Language**, then restart MFE for the change to take effect.
- Choose **System**, **Light** or **Dark** under **Theme**. System follows your Windows theme.
- Select the **Accent Colour** swatch to choose a colour for the interface.
- Under **Game Paths**, use **Browse** or enter the Mass Effect Legendary Edition folder if MFE hasn't found the right installation. Choose the main folder containing `Game\Launcher\MassEffectLauncher.exe`. A browsed path is applied immediately; a typed path is applied when you press Enter, click away or close Settings.

If you change to another installation, rebuild the databases for the games you use through **Mesh/Texture Databases**. The previous installation's automatically found assets won't be used with the new game directory.

![Settings with language, theme, accent colour and troubleshooting options](images/settings.png)

## Updates

MFE checks GitHub for a newer release when it starts. If one is available, click **Update Available** in the status bar to open its release page and download it. Updates aren't installed automatically.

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
| **Custom mesh** (`.gltf`, `.glb`, `.psk`, `.pskx`) | A mesh that can be assigned head materials and previewed with your chosen settings. The result can be exported to PCC, or its material settings exported to an MFE RON. This is an advanced workflow. |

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

Colour swatches can be selected to open the colour picker. Other material sliders control things like shine and the strength of particular effects. The available settings depend on the face being edited.

For a first go, try changing **Iris Colour**. Click **Edit** beside the colour, pick something gloriously unsubtle and have a look at the preview. **Apply** keeps it and **Cancel** puts it back.

### Textures

The **Textures** sections contain choices for the relevant part of the face. A different texture can change skin detail, makeup or other surface features, depending on the slot. More choices can be found once the game's database has been built, and you can search for the texture itself manually.

### Hair and accessories

Hair and accessory meshes can be changed using the selectors above the Features and Bones tabs. For human faces, the **Hair** category in Features brings together supported hair shape, colour and texture controls. The controls offered depend on the face and hair being used.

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
