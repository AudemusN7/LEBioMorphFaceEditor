# Morph Face Editor

Morph Face Editor (MFE) is a Windows tool for editing Shepard and NPC faces in Mass Effect Legendary Edition, with a live 3D preview. For most players, opening a Shepard save (`.pcsav`) is the easiest place to start. Mod developers can also work with NPC faces and custom head meshes.

**Download:** [Nexus Mods](https://www.nexusmods.com/masseffectlegendaryedition/mods/3477) · [GitHub Releases](https://github.com/AudemusN7/LEBioMorphFaceEditor/releases)

![Morph Face Editor editing a Shepard career save](documentation/images/player-workspace.png)

## Core features

- Edit Shepard directly in a PC save, or import headmorphs previously exported from save editors or MFE itself.
- Create and edit Human, Asari, Salarian, Turian, Krogan, Batarian and Vorcha NPC faces. [Female Turians and Batarians](documentation/NPC-FACES.md#create-a-new-npc-face) are supported with the appropriate mods installed.
- Change face shape, materials, textures, hair and accessories, with Undo/Redo while you experiment.
- Try different lighting presets and [preview Shepard's Renegade scars](documentation/PLAYER-FACES.md#preview-renegade-scars) in LE2 and LE3.
- Randomise a face or selected features. Try **Cursed Mode** when conventional beauty standards are simply too tame for you.
- Assign NPC faces and materials to actors, and convert Shepard or compatible NPC heads between LE1, LE2 and LE3.
- Share headmorphs and material presets, or import PSK/glTF meshes for advanced material work.
- Export head, hair and accessory meshes as PSK or glTF, with optional material and texture files for your modelling tool.

## Requirements

- 64-bit Windows.
- [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) — choose the Windows **x64** installer.
- Mass Effect Legendary Edition (Steam/EA/Game Pass etc)

MFE uses meshes and textures from your installed games and mods. Game assets aren't included with the editor.

## Documentation

The release ZIP contains only **MorphFaceEditor.exe**. The guides live here on GitHub.

If you just want to give Shepard a new haircut or fix that nose you only noticed halfway through Eden Prime, start with [Getting Started](documentation/GETTING-STARTED.md) and [Player Faces](documentation/PLAYER-FACES.md).

| Guide | Level |
| --- | --- |
| [Getting Started](documentation/GETTING-STARTED.md) | Beginner |
| [Player Faces](documentation/PLAYER-FACES.md) | Beginner |
| [Editing Faces](documentation/EDITING-FACES.md) | Beginner, with advanced sections |
| [NPC Faces and Actor Assignment](documentation/NPC-FACES.md) | Intermediate |
| [Custom Meshes](documentation/CUSTOM-MESHES.md) | Advanced |
| [Materials, Textures and Attachments](documentation/MATERIALS-TEXTURES-AND-ATTACHMENTS.md) | Detailed reference |
| [Saving, Exporting and Conversion](documentation/SAVING-EXPORTING-AND-CONVERSION.md) | Reference |
| [Shortcuts and Gestures](documentation/SHORTCUTS-AND-GESTURES.md) | Reference |
| [Troubleshooting and Limitations](documentation/TROUBLESHOOTING-AND-LIMITATIONS.md) | Reference |

## Launching the editor

1. Extract **MorphFaceEditor.exe** from the release ZIP into a folder of your choice.
2. Run **MorphFaceEditor.exe**.
3. On the welcome screen, click **Build Mesh/Texture Databases**.
4. Click **Rebuild** beside the game you need, or **Rebuild All** for all detected games. Close the database window once the scan finishes.
5. Open your file through **File → Open File**, or drag it onto the editor.

The scan finds assets without changing game files. After installing or removing mods, use **Mesh/Texture Databases → Rescan Mods**.

If MFE hasn't found your installation, choose the **Mass Effect Legendary Edition Directory** under **File → Settings → Game Paths**, then build the databases. Changing to a different installation makes the old databases **Outdated**; use **Rebuild** for the games you need. See [Getting Started](documentation/GETTING-STARTED.md#settings) for the steps.

## Saving your work

Use **File → Save File** (Ctrl+S) to update an open save or PCC, or **Save As** (Ctrl+Shift+S) for a separate copy.

Exports are separate files. Follow the Player or NPC guide above to apply them in game.

## Limitations

- Career-save editing supports Legendary Edition PC saves.
- Available controls depend on the face. Vorcha have material controls and can have editable bones, but don't have morph sliders.
- MFE uses the game's own materials to preview your face. Lighting and animation can still make it look different in game.
- MFE saves and exports files; it doesn't install the finished mod.

## Problems or questions

Check [Troubleshooting and Limitations](documentation/TROUBLESHOOTING-AND-LIMITATIONS.md) first. Report problems through [GitHub Issues](https://github.com/AudemusN7/LEBioMorphFaceEditor/issues) or the Nexus mod page. Include the steps that caused it and a diagnostic ZIP from **File → Settings → Export Logs**.

## Special thanks

- **Mgamerz** — LEC support, advice and the inspiration for Cursed Mode.
- **DropTheSquid** — glTF export reference and BioMorphFace experiments.
- **HenBagle** — BioMorphFace experiments.
- **Karlitos** — Trilogy Save Editor formats and CLI.
- **BioWare** — For everything. Ad Astra Per Aspera.

For third-party credits and licences, open **About → About MFE** in the editor.

## AI Disclosure
This tool was developed over the course of 3 months with extensive assistance from OpenAI's Codex, which wrote the majority of the application's code. However, all features, functionality and design decisions were directed by me, with extensive hands-on testing, debugging and validation throughout development. While AI was responsible for much of the implementation, the vision, quality standards and responsibility for the finished application remain entirely my own based on my own extensive knowledge of Mass Effect modding, and backed by Legendary Explorer's human-written code as foundational.
