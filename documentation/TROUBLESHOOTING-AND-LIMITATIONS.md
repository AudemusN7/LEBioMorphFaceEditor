# Troubleshooting and Limitations

Start with the error message MFE gives you, then check the relevant section below. If you're still stuck, [export a diagnostic ZIP](#report-a-problem) and include it with your report on [GitHub](https://github.com/AudemusN7/LEBioMorphFaceEditor/issues) or the [Bugs tab on Nexus](https://www.nexusmods.com/masseffectlegendaryedition/mods/3477?tab=bugs).

## MFE won't start

1. Extract **MorphFaceEditor.exe** from the ZIP and run it from the folder you chose. It's the only file in the release ZIP.
2. If Windows reports a missing .NET runtime, install the **.NET 10 Desktop Runtime** for **Windows x64** from [Microsoft's download page](https://dotnet.microsoft.com/en-us/download/dotnet/10.0), then try again.
3. If MFE closes before you can reach Settings, look for the latest log in `%LocalAppData%\LE BioMorphFace Editor\Logs` and include it with your report.

## A game or database is unavailable

Make sure you have Mass Effect Legendary Edition properly installed. In **File → Settings → Game Paths**, check that the selected directory is the Legendary Edition folder containing `Game\Launcher\MassEffectLauncher.exe`. If necessary, browse to the correct folder; it applies immediately.

Open **Mesh/Texture Databases** and click **Rebuild** beside the game you need. If MFE marks an existing database as **Outdated**, rebuild it. Changing the game directory also makes databases built for the previous installation outdated: use a full **Rebuild** for each game you need, not just **Rescan Mods**.

After installing or removing mods, use **Rescan Mods** to refresh an existing database. Build the main database first if you haven't done that yet. Retry the import or reopen the face after the scan. For custom meshes, reimport the mesh to refresh its material choices.

If MFE can't find `EntryMenu.pcc` in LE1 or `BioP_Char.pcc` in LE2 or LE3, double-check **Game Paths** even if the database says **Ready**. MFE looks in the selected game installation for these files. If the problem persists, include the game and the folder you've selected in your report.

## Hair, accessories or textures are missing

1. Check that any mods required by the headmorph are installed for the game you're editing. A RON tells the game which hairstyle and textures to use. You'll still need the mods that supply them.
2. Refresh that game's database and retry the import.
3. If a mod asset still doesn't appear, add its PCC asset through **Mesh/Texture Databases → Add Custom Asset**. Follow [Materials, Textures and Attachments](MATERIALS-TEXTURES-AND-ATTACHMENTS.md#adding-a-missing-texture-or-mesh) for the steps.

Shepard needs hair and textures the game can load in every area. Adding an NPC's hairstyle to the database won't necessarily make it available to Shepard.

Read the import warnings carefully, as missing assets don't all behave the same way:

- **An existing PCSAV's unavailable hair/accessory reference:** MFE keeps the original reference unless you change it. Leave it alone if you want to preserve the saved selection while sorting out the missing preview asset.
- **A full Player RON's missing attachment:** the import can fail until the required asset is available.
- **An NPC RON's missing attachment:** MFE can skip it and import the rest of the head, with a warning.
- **A missing texture in a full headmorph RON:** MFE can skip that override and use the material's inherited texture instead. That may change the appearance, so check the result.

## The editor is empty or some controls are disabled

For a PCC, select a face and click **Load Selected Face**, double-click it, or press **Enter** with the face list focused. Selecting a row alone doesn't load it.

If you're editing a default Shepard, the PCSAV may not contain a custom headmorph. Accept the offer to create one if you want to start a custom face, then save the career when you're ready.

If a slider seems to have no effect, check **LOD** above the preview and try **LOD 0**. Some features don't affect every LOD.

If you [imported a sculpted Player head](PLAYER-FACES.md#import-a-sculpted-player-head), MFE keeps the shape you imported and hides the morph sliders. If you're in a **Custom Mesh Workspace** and can't see any material controls, [assign the material slots](CUSTOM-MESHES.md#assign-the-materials) first.

If **Female Turian [TUF]** or **Female Batarian [BAF]** is missing from **New NPC Morph**, check that you have a compatible face installed for that game and use **Rescan Mods**. Some older heads only support material editing. See [Create a new NPC face](NPC-FACES.md#create-a-new-npc-face).

Some unavailable controls are intentional; check [Known limits](#known-limits) below.

## The preview looks wrong

- Choose **Material → Shaded** for the normal appearance. Diagnostic colours and Unlit mode are inspection views.
- Choose **Studio** from the lighting presets on the left of the preview. Check **Post Processing** if the overall appearance looks different from what you expected.
- Click **Front**, **¾ View** or **Side** to reset the camera.
- Tick **Hair / Accessory** if the selected attachment is hidden in the preview.
- Check the texture, mask and strength settings for the affected part of the face. A colour change won't reveal a marking if its mask excludes that region or its strength is zero.

For scalp seams or a painted hairline beneath the wrong hairstyle, check the hair/scalp pairing. See [Hair and scalp matching](MATERIALS-TEXTURES-AND-ATTACHMENTS.md#hair-and-scalp-matching).

If MFE reports **Preview unavailable** or a preview failure, save your work if possible, restart the editor and try again. If it keeps happening, export logs and include the exact error.

### Part of the face is blank

If you're working with a custom mesh, check that you've [assigned a material](CUSTOM-MESHES.md#assign-the-materials) to each part of the head. A newly imported mesh starts out white.

If the status bar says **Game shaders unavailable**, MFE couldn't show one or more of the materials as they'd appear in game. You can still edit the face. Check the result in game before replacing a texture that might be perfectly fine.

### Shepard's scars look different in game

The [Paragon/Renegade bar](PLAYER-FACES.md#preview-renegade-scars) lets you try out all five stages. Moving it won't change your save. Open the actual career save to preview the stage for that Shepard. The bar is hidden if you've had the scars surgically removed, and there's no scar system in LE1.

If the whole eye is glowing red, check whether you've used an [NPC eye texture](MATERIALS-TEXTURES-AND-ATTACHMENTS.md#human-male-and-female) on Shepard.

### The face shape looks broken

If **Fix Morph** appears below **Load Selected Face**, MFE has found a mismatch between the saved face shape and its slider values that it can repair. Click it, check the rebuilt result and save or export the face if you're happy with it. Use **Undo** to restore the original shape. See [Fix Morph](EDITING-FACES.md#repair-a-face-with-fix-morph) for more detail.

## A RON won't import

Check which kind of RON you have. If MFE exported it, you can see this at the top of the file by opening it in a text editor. Right-click the face in MFE and choose the matching option.

| File | Action on an open face |
| --- | --- |
| Full headmorph | **Import Morph Face** |
| Morph slider preset | **Import Morphs** |
| MFE material preset | **Import Materials** |
| TSE material preset for a custom mesh | Assign compatible Human materials first, then choose **Import TSE RON**. |

Use a compatible game and archetype. If you need to move a full head between games, follow [Saving, Exporting and Conversion](SAVING-EXPORTING-AND-CONVERSION.md#convert-a-face-to-another-game).

For a previously exported legacy Gibbed Save Editor headmorph, open the `.me2headmorph` or `.me3headmorph` through **File → Open File** and choose LE2 or LE3 respectively. See [Player Faces](PLAYER-FACES.md) for the route into a career save.

An untagged LE1/LE2 RON may need you to choose its game when opening it. A TSE material preset has no head geometry; when opened on its own, MFE loads a generic head to preview its materials. Choose the intended game and gender if prompted.

If the message mentions missing assets or an unavailable database, sort that out before retrying the file. Changing the import action won't supply a missing hairstyle or texture.

## Saving or exporting fails

Keep MFE open while you check the error, so you can still access your edits.

For a file-access or destination error, try **Save As** to a folder you can write to, or export to a new file. If MFE says the source changed since you opened it, keep your edits in a separate output before reopening that source.

If a material or morph-only RON saves successfully but MFE still shows unsaved changes, check whether you've also edited something that format doesn't contain. Export the full headmorph or a PCC to keep those other edits.

For a face export to PCC, use **Save File** to update the currently open package. **Export to PCC** expects a different destination. Custom mesh exports create a new mesh-and-material package, so they use a different save dialog.

Mesh export requires the supported UModel build. If it is missing, export a mesh once from Legendary Explorer to install it, then retry in MFE. Keep the exported mesh, head `.mfe.json` sidecar, any glTF `.bin` files, and the material files and textures together. Textured exports approximate the materials for a modelling tool; packed maps may need manual setup.

Read [Saving, Exporting and Conversion](SAVING-EXPORTING-AND-CONVERSION.md) for the output choices. If the failure continues, export diagnostic logs while the problem and your current edits are still available.

## The game still shows the old face

For Shepard, save the edited PCSAV and load that specific save in game. Exporting a RON alone doesn't update a career.

For an NPC, check both **Assign Morph to Actor** and **Assign Materials to Actor**, then save the PCC. Exporting a face into a package doesn't automatically assign it to an actor. Follow [NPC Faces and Actor Assignment](NPC-FACES.md) for the complete workflow.

Check that your mod uses the edited PCC and that another installed package isn't overriding it. MFE saves and exports files; it doesn't install the finished mod for you.

## Conversion fails or changes the appearance

Build databases for both games. If you're converting into an existing PCC, choose one from the target game containing an editable face of the same archetype. If it has no suitable face, create a new conversion PCC first, then export the converted face into your intended package.

Read the conversion report for unsupported sliders and missing hair or textures. **Split Side** resets when converting a female head to LE3. Hair uses the target game's textures, so you'll need to reapply any custom hair texture to the converted face. See [Convert a face to another game](SAVING-EXPORTING-AND-CONVERSION.md#convert-a-face-to-another-game).

## Known limits

| Workflow | What to expect |
| --- | --- |
| Career saves | Open Legendary Edition **PC** PCSAV files. Import legacy ME2/ME3 headmorphs through the separate Gibbed route. |
| Vorcha [ALN] | You can edit materials and, on compatible heads, bones. Morph sliders, Fix Morph and morph conversion aren't available. |
| Unrecognised or unverified geometry | MFE may preserve the authored shape without offering morph sliders. Bone editing needs a verified rig. |
| Custom meshes | Use up to eight distinct used material slots. Bone adjustments and attachments are preview only; check [Custom Meshes](CUSTOM-MESHES.md) before exporting. |
| Actor assignment | Update existing hair/accessory components. Use Legendary Explorer for structural changes such as adding missing mesh components. |

## Report a problem

1. Leave the affected file open if possible, and wait for any active operation to finish.
2. Open **File → Settings**.
3. Under **Generate Troubleshooting Logs**, click **Export Logs** and choose where to save the ZIP.
4. Include the ZIP with your report when you send it to me.

The ZIP can include recent logs, the open workspace with your current edits and the mesh/texture databases. Exporting it won't save those edits back to the original file. If you're posting the ZIP publicly, check you're happy to share what's inside first.

Include the MFE version from the title bar, the game and face type, the file format, the exact error, and the steps needed to reproduce it. Mention relevant mods or custom assets. If the file won't open at all, include the input file or a link to its download where possible.

Use **Open Current Log** in Settings if you just want to inspect the current session's log.

![Settings showing Export Logs, Open Current Log and Delete Application Data](images/settings.png)

## Reset MFE's application data

If you need a clean MFE setup or want to fully delete all traces of it from your PC, save your work and export any useful diagnostic logs first. Open **File → Settings**, click **Delete Application Data**, then confirm **Clear and Exit**.

This clears MFE's preferences, logs, temporary workspaces and mesh/texture databases, then closes the editor. It doesn't uninstall mods or change the game installation. Restart MFE, reapply your preferences and rebuild the databases you need.

[Back to the documentation](../README.md#documentation)
