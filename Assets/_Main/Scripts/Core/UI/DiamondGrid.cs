using UnityEngine;

public class DiamondGrid : MonoBehaviour
{
    public GameObject tilePrefab;  // 菱形预制件
    public int gridSize = 4;  // 多少行/列
    public float cellSize = 100f;  // 每个菱形的大小

    void Start()
    {
        GenerateGrid();
    }

    void GenerateGrid()
    {
        for (int row = 0; row < gridSize; row++)
        {
            for (int col = 0; col < gridSize; col++)
            {
                Vector2 position = CalculatePosition(row, col);
                CreateTile(position);
            }
        }
    }

    Vector2 CalculatePosition(int row, int col)
    {
        float xOffset = cellSize * 0.75f;  // X 轴偏移
        float yOffset = cellSize * 0.75f;  // Y 轴偏移

        float x = col * xOffset - row * (xOffset / 2);
        float y = row * yOffset;

        return new Vector2(x, -y);  // UI 里的 Y 轴是反的
    }

    void CreateTile(Vector2 position)
    {
        GameObject newTile = Instantiate(tilePrefab, transform);
        newTile.GetComponent<RectTransform>().anchoredPosition = position;
    }
}