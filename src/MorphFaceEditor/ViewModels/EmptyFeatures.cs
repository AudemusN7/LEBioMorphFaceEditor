using MorphFaceEditor.Infrastructure;
using MorphFaceEditor.Services;

namespace MorphFaceEditor.ViewModels;

/// <summary>Display-only defaults while the editor has no face or editing session.</summary>
public sealed class EmptyFeatures
{
    public IReadOnlyList<EditorCategoryDefinition> Categories { get; } = new HumanMaleFeatureMetadataCatalog().Categories;
    public EditorCategoryDefinition SelectedCategory { get; set; }

    public string AttachmentMeshesHeading => Loc.Text("loc_VM_faceEditor_attachmentHeading");
    public bool IsMeshDatabaseUnavailable => false;
    public string AttachmentRegistryNotice => string.Empty;
    public bool CanEditAttachments => false;
    public IReadOnlyList<HairMeshEditorViewModel> AttachmentMeshes { get; } =
    [
        new(new(null), [], Loc.Text("loc_VM_faceEditor_hairMesh"), 0),
        new(new(null), [], Loc.Text("loc_VM_faceEditor_accessoryMesh"), 1)
    ];

    public IReadOnlyList<PlaceholderGroup> Groups { get; }

    public EmptyFeatures()
    {
        SelectedCategory = Categories[0];
        AttachmentMeshes[0].SetRandomiseCommand(new RelayCommand(() => { }, () => false));
        Groups =
        [
            Group("character", "Anderson", "Joker", "Kaiden", "Eastwood", "Jacob", "Shepard"),
            Group("race", "race_oldAsn", "race_yngAsn", "race_oldBlk", "race_yngBlk", "race_oldCauc", "race_yngCauc")
        ];
    }

    private PlaceholderGroup Group(string key, params string[] names) =>
        new(SelectedCategory.SliderGroups.Single(group => group.Key == key).Label,
            names.Select(name => MetadataTextCatalog.Resolve(MorphFaceMetadataCatalogRegistry.HumanMale, name)?.Label ?? name).ToArray());

    public sealed record PlaceholderGroup(string Label, string[] Labels);
}
