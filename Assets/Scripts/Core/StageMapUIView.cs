using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public class StageMapUIView : MonoBehaviour
{
    private static StageMapUIView instance;

    [Header("Map Window")]
    [SerializeField] private GameObject mapRoot;
    [SerializeField] private ScrollRect scrollRect;

    [Header("Dynamic CSV Node UI")]
    [SerializeField] private bool generateRuntimeNodes = true;
    [SerializeField] private RectTransform nodeContainer;
    [SerializeField] private MapNodeButtonUI nodeButtonPrefab;
    [SerializeField] private Vector2 firstLayerAnchoredPosition = Vector2.zero;
    [SerializeField] private float firstLayerTopPadding = 220f;
    [SerializeField] private float horizontalSpacing = 180f;
    [SerializeField] private float verticalSpacing = 160f;
    [SerializeField] private bool positiveLayerMovesDown = true;
    [SerializeField] private bool rebuildRuntimeNodesOnShow = true;
    [SerializeField] private float scrollContentPadding = 80f;
    [SerializeField] private float wheelScrollSensitivity = 40f;
    [SerializeField] private bool resetScrollPositionOnShow = true;

    private readonly List<MapNodeButtonUI> generatedButtons = new List<MapNodeButtonUI>();

    public static StageMapUIView Instance
    {
        get
        {
            if (instance == null)
            {
                instance = FindLoadedInstance();
            }

            return instance;
        }
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Debug.LogWarning("[StageMapUIView] Multiple map views found. The latest enabled view will be used.");
        }

        instance = this;
        EnsureMapRoot();
        EnsureScrollRect();
    }

    private void OnEnable()
    {
        instance = this;
    }

    private void OnDestroy()
    {
        if (instance == this)
        {
            instance = null;
        }
    }

    private void Reset()
    {
        mapRoot = gameObject;
        nodeContainer = transform as RectTransform;
        scrollRect = GetComponent<ScrollRect>();
    }

    public void ShowMap()
    {
        EnsureMapRoot();
        mapRoot.SetActive(true);

        if (rebuildRuntimeNodesOnShow)
        {
            RebuildRuntimeNodeButtons();
        }

        ResetScrollPositionToTop();
        MapNodeButtonUI.RefreshAllButtons();
    }

    public void HideMap()
    {
        EnsureMapRoot();
        mapRoot.SetActive(false);
    }

    public void RebuildRuntimeNodeButtons()
    {
        if (!generateRuntimeNodes || nodeContainer == null || nodeButtonPrefab == null)
        {
            return;
        }

        StageMapManager mapManager = StageMapManager.EnsureInstance();
        IReadOnlyList<MapNodeData> nodes = mapManager.AllRuntimeNodes;
        if (nodes == null || nodes.Count == 0)
        {
            return;
        }

        ClearGeneratedButtons();
        EnsureScrollRect();

        Dictionary<int, List<MapNodeData>> nodesByLayer = GroupNodesByLayer(nodes);
        List<int> sortedLayers = new List<int>(nodesByLayer.Keys);
        sortedLayers.Sort();

        float yDirection = positiveLayerMovesDown ? -1f : 1f;
        int firstLayerIndex = sortedLayers[0];
        for (int i = 0; i < sortedLayers.Count; i++)
        {
            int layerIndex = sortedLayers[i];
            int layerOffset = layerIndex - firstLayerIndex;
            List<MapNodeData> layerNodes = nodesByLayer[layerIndex];
            layerNodes.Sort(CompareNodeId);

            float y = firstLayerAnchoredPosition.y - firstLayerTopPadding + layerOffset * verticalSpacing * yDirection;
            for (int nodeIndex = 0; nodeIndex < layerNodes.Count; nodeIndex++)
            {
                MapNodeButtonUI button = Instantiate(nodeButtonPrefab, nodeContainer);
                button.BindRuntimeNode(layerNodes[nodeIndex]);

                RectTransform rectTransform = button.transform as RectTransform;
                if (rectTransform != null)
                {
                    rectTransform.anchoredPosition = StageMapUILayoutUtility.CalculateCenteredRowPosition(
                        nodeIndex,
                        layerNodes.Count,
                        horizontalSpacing,
                        firstLayerAnchoredPosition.x,
                        y);
                }

                generatedButtons.Add(button);
            }
        }

        EnsureScrollableContent(sortedLayers);
    }

    private Dictionary<int, List<MapNodeData>> GroupNodesByLayer(IReadOnlyList<MapNodeData> nodes)
    {
        Dictionary<int, List<MapNodeData>> result = new Dictionary<int, List<MapNodeData>>();
        for (int i = 0; i < nodes.Count; i++)
        {
            MapNodeData node = nodes[i];
            if (node == null)
            {
                continue;
            }

            if (!result.TryGetValue(node.LayerIndex, out List<MapNodeData> layerNodes))
            {
                layerNodes = new List<MapNodeData>();
                result[node.LayerIndex] = layerNodes;
            }

            layerNodes.Add(node);
        }

        return result;
    }

    private void EnsureScrollableContent(List<int> sortedLayers)
    {
        if (nodeContainer == null || sortedLayers == null || sortedLayers.Count == 0)
        {
            return;
        }

        RectTransform scrollContent = scrollRect != null ? scrollRect.content : null;
        float neededHeight = CalculateNeededContentHeight(sortedLayers);
        float viewportHeight = GetViewportHeight();
        float contentHeight = Mathf.Max(neededHeight, viewportHeight);

        if (scrollContent != null)
        {
            scrollContent.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, contentHeight);
        }

        if (nodeContainer != scrollContent)
        {
            nodeContainer.anchorMin = new Vector2(0.5f, 1f);
            nodeContainer.anchorMax = new Vector2(0.5f, 1f);
            nodeContainer.pivot = new Vector2(0.5f, 1f);
            nodeContainer.anchoredPosition = Vector2.zero;
        }

        nodeContainer.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, contentHeight);
    }

    private float CalculateNeededContentHeight(List<int> sortedLayers)
    {
        if (generatedButtons.Count == 0)
        {
            int minLayer = sortedLayers[0];
            int maxLayer = sortedLayers[sortedLayers.Count - 1];
            return Mathf.Abs(maxLayer - minLayer) * verticalSpacing + verticalSpacing + scrollContentPadding * 2f;
        }

        float bottom = float.MaxValue;
        for (int i = 0; i < generatedButtons.Count; i++)
        {
            MapNodeButtonUI button = generatedButtons[i];
            RectTransform rectTransform = button != null ? button.transform as RectTransform : null;
            if (rectTransform == null)
            {
                continue;
            }

            float height = rectTransform.rect.height;
            if (height <= 0f)
            {
                height = rectTransform.sizeDelta.y;
            }

            if (height <= 0f)
            {
                height = 100f;
            }

            float buttonBottom = rectTransform.anchoredPosition.y - height * rectTransform.pivot.y;
            bottom = Mathf.Min(bottom, buttonBottom);
        }

        if (bottom == float.MaxValue)
        {
            int minLayer = sortedLayers[0];
            int maxLayer = sortedLayers[sortedLayers.Count - 1];
            return Mathf.Abs(maxLayer - minLayer) * verticalSpacing + verticalSpacing + scrollContentPadding * 2f;
        }

        return Mathf.Abs(bottom) + scrollContentPadding;
    }

    private void ClearGeneratedButtons()
    {
        for (int i = generatedButtons.Count - 1; i >= 0; i--)
        {
            MapNodeButtonUI button = generatedButtons[i];
            if (button == null)
            {
                continue;
            }

            if (Application.isPlaying)
            {
                Destroy(button.gameObject);
            }
            else
            {
                DestroyImmediate(button.gameObject);
            }
        }

        generatedButtons.Clear();
    }

    private void EnsureMapRoot()
    {
        if (mapRoot == null)
        {
            mapRoot = gameObject;
        }
    }

    private void EnsureScrollRect()
    {
        if (scrollRect == null)
        {
            scrollRect = GetComponent<ScrollRect>();
        }

        if (scrollRect == null)
        {
            scrollRect = GetComponentInParent<ScrollRect>();
        }

        if (scrollRect != null && wheelScrollSensitivity > 0f && scrollRect.scrollSensitivity < wheelScrollSensitivity)
        {
            scrollRect.scrollSensitivity = wheelScrollSensitivity;
        }
    }

    private float GetViewportHeight()
    {
        RectTransform viewport = scrollRect != null && scrollRect.viewport != null
            ? scrollRect.viewport
            : scrollRect != null
                ? scrollRect.transform as RectTransform
                : null;

        return viewport != null ? viewport.rect.height : 0f;
    }

    private void ResetScrollPositionToTop()
    {
        if (!resetScrollPositionOnShow)
        {
            return;
        }

        EnsureScrollRect();
        if (scrollRect == null)
        {
            return;
        }

        Canvas.ForceUpdateCanvases();
        scrollRect.verticalNormalizedPosition = 1f;
        scrollRect.horizontalNormalizedPosition = 0.5f;
    }

    private static int CompareNodeId(MapNodeData left, MapNodeData right)
    {
        return string.Compare(left.NodeId, right.NodeId, System.StringComparison.OrdinalIgnoreCase);
    }

    private static StageMapUIView FindLoadedInstance()
    {
        StageMapUIView[] views = Resources.FindObjectsOfTypeAll<StageMapUIView>();
        for (int i = 0; i < views.Length; i++)
        {
            StageMapUIView view = views[i];
            if (view == null || view.hideFlags != HideFlags.None || !view.gameObject.scene.IsValid())
            {
                continue;
            }

            return view;
        }

        return null;
    }
}
