using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem.iOS;
using UnityEngine.UI;

public class GalleryMenu : MonoBehaviour
{
    [SerializeField] private CanvasGroup root;
    private CanvasGroupController rootCG;

    [SerializeField] private Sprite[] galleryIcons;

    [SerializeField] private Button[] galleryPreviewButtons;

   // [SerializeField] private Button panelSelectionButtonPrefab;
   // [SerializeField] private Button nextButton;
   // [SerializeField] private Button perviousButton;

   [SerializeField] private CanvasGroup previewPanel;
   private CanvasGroupController previewPanelCG;

   [SerializeField] private Button BackButton;
   [SerializeField] private RawImage image;

   private bool initialized = false;

   private int previewsPerPage => 16;
    // Start is called before the first frame update
    void Start()
    {
        rootCG = new CanvasGroupController(this, root);
        previewPanelCG = new CanvasGroupController(this, previewPanel);

        GalleryConfig.Load();
        
        GetAllGalleryIcons();
    }

    public void Open()
    {
        if (!initialized)
            Initialize();
        rootCG.Show(immediate: true);
        rootCG.SetInteractabelState(true);
    }

    public void Close()
    {
        rootCG.SetInteractabelState(false);
        rootCG.Hide(immediate: true);
        
    }

    private void GetAllGalleryIcons()
    {
        galleryIcons = Resources.LoadAll<Sprite>(FilePaths.resources_galleryIcon);
    }

    private void Initialize()
    {
        initialized = true;

        ConstructNavBar();
       // LoadPage(1);
    }

    private void ConstructNavBar()
    {
        int totalImages = galleryIcons.Length;

        int targetPages = ((int)Mathf.Ceil((float)totalImages / previewsPerPage));

        for (int i = 1; i <= targetPages; i++)
        {

        }
    }

    private void LoadPage(int pageNumber)
    {

    }

    public void ShowPreviewIamge(Sprite image)
    {
        string texturePath = FilePaths.resources_gallery + image.name;

        Texture2D texture = Resources.Load<Texture2D>(texturePath);

        previewPanelCG.Show(immediate:true);
        previewPanelCG.SetInteractabelState(true);
    }

    public void HidePreviewImage()
    {
        previewPanelCG.Hide(immediate: true);
        previewPanelCG.SetInteractabelState(false);
    }
}
