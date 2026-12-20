using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

public class ParkBackground : MonoBehaviour
{
    [SerializeField] private Texture2D tiles;
    [SerializeField] private Material unlit;

    private readonly List<Object> generated = new();
    private readonly List<Vector2> trail = new();
    private readonly List<Vector2> trees = new();
    private System.Random random;

    private void Awake()
    {
        int level = gameObject.scene.buildIndex;
        random = new System.Random(350 + level);
        CreateMeadow();
        CreatePaths(level);
        PlantTrees();
    }

    private void CreateMeadow()
    {
        var grass = Place("Grass", Crop(48, 104, 32, 32), Vector2.zero, -1000);
        grass.drawMode = SpriteDrawMode.Tiled;
        grass.size = new Vector2(192, 144);
        grass.color = new Color(0.65f, 0.71f, 0.69f);
        // Break up the repeated grass tile with broad patches of sun and shade.
        const int width = 384, height = 288;
        var colors = new Color32[width * height];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            float light = Mathf.PerlinNoise(x * 0.09f, y * 0.09f);
            colors[y * width + x] = Color.Lerp(new Color32(42, 84, 66, 156), new Color32(144, 158, 74, 156), light);
        }
        Place("Meadow shade", MakeSprite(colors, width, height, 2), Vector2.zero, -999);
    }

    private void CreatePaths(int level)
    {
        // The shop and the approach corridor are common to all three maps.
        Path("West path", new(-71, -9), new(-59, -7), new(-53, -3), new(-51, 3),
            new(-47, 7), new(-39, 9), new(-30, 8), new(-23, 12), new(-18, 19), new(-14, 33));
        Path("South path", new(-57, -6), new(-53, -14), new(-46, -18), new(-29, -17),
            new(-23, -13), new(-20, -8), new(-14, -6), new(-8, -8), new(-5, -16), new(1, -22), new(7, -39));
        if (level == 3)
        {
            Path("North path", new(-23, 12), new(-14, 16), new(-10, 24), new(4, 28), new(7, 45));
            Path("East path", new(41, 54), new(42, 30), new(47, 22), new(59, 16), new(64, 5), new(78, -2));
            Path("Riverside path", new(-7, -10), new(8, -12), new(21, -8), new(32, -10), new(48, -9), new(65, -16));
        }
        else
        {
            Path("North path", new(-23, 12), new(-17, 10), new(-10, 13), new(-7, 21),
                new(0, 25), new(17, 26), new(24, 30), new(45, 37));
            float east = level == 2 ? 48f : 42f;
            Path("East path", new(34, 33), new(38, 21), new(east, 13), new(east + 4, 2),
                new(east, -10), new(east + 1, -19), new(60, -26));
            float south = level == 2 ? -28f : -20f;
            Path("Garden path", new(1, -22), new(13, south), new(27, south - 2), new(east + 1, -19));
        }

    }

    private void PlantTrees()
    {
        var canopy = Crop(144, 56, 48, 48);
        var shade = Crop(96, 56, 48, 48);
        var bushes = new[] { Crop(80, 104, 16, 16), Crop(80, 120, 16, 16) };
        var floor = GameObject.Find("Tilemap (1)")?.GetComponent<Tilemap>();
        if (floor == null) return;
        var bounds = floor.localBounds;
        for (float y = bounds.min.y - 13; y < bounds.max.y + 14; y += 5)
        for (float x = bounds.min.x - 24; x < bounds.max.x + 25; x += 6)
        {
            var center = new Vector2(x + Range(-2, 2), y + Range(-2, 2));
            int count = random.Next(1, 5);
            for (int i = 0; i < count; i++)
            {
                var p = center + new Vector2(Range(-3, 3), Range(-2, 2));
                if (floor.HasTile(floor.WorldToCell(p)) || trail.Exists(t => (t - p).sqrMagnitude < 3f))
                    continue;
                bool tree = i < 2 && !trees.Exists(t => (t - p).sqrMagnitude < 6f);
                if (tree) trees.Add(p);
                var plant = Place(tree ? "Tree" : "Bush", tree ? canopy : bushes[random.Next(2)], p, tree ? -950 : -960);
                plant.transform.localScale = Vector3.one * Range(0.85f, 1.45f);
                plant.flipX = random.Next(2) == 0;
                plant.color = Color.Lerp(new Color(0.77f, 0.94f, 1f), new Color(1f, 0.86f, 0.62f), Range(0, 1));
                if (!tree) continue;
                var shadow = Place("Shadow", shade, Vector2.zero, -970);
                shadow.transform.SetParent(plant.transform, false);
                shadow.transform.localPosition = new Vector3(0.32f, -0.38f, 0);
                shadow.transform.localScale = Vector3.one * 1.16f;
                shadow.color = new Color(0.04f, 0.09f, 0.08f, 0.45f);
            }
        }
    }

    private float Range(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());

    private Sprite Crop(int x, int y, int w, int h)
    {
        var sprite = Sprite.Create(tiles, new Rect(x, y, w, h), Vector2.one * 0.5f, 16, 0, SpriteMeshType.FullRect);
        generated.Add(sprite);
        return sprite;
    }

    private SpriteRenderer Place(string label, Sprite sprite, Vector2 position, int order)
    {
        var item = new GameObject(label).AddComponent<SpriteRenderer>();
        item.transform.SetParent(transform, false);
        item.transform.localPosition = position;
        item.sprite = sprite;
        item.sharedMaterial = unlit;
        item.sortingLayerName = "Back";
        item.sortingOrder = order;
        return item;
    }

    private void Path(string label, params Vector2[] points)
    {
        const int density = 8;
        var bounds = new Bounds(points[0], Vector3.zero);
        foreach (var p in points) bounds.Encapsulate(p);
        bounds.Expand(4f);
        int width = Mathf.CeilToInt(bounds.size.x * density);
        int height = Mathf.CeilToInt(bounds.size.y * density);
        var pixels = new Color32[width * height];
        for (int i = 1; i < points.Length; i++)
        {
            int steps = Mathf.CeilToInt(Vector2.Distance(points[i - 1], points[i]) * density);
            for (int j = 0; j < steps; j++)
            {
                var p = Vector2.Lerp(points[i - 1], points[i], j / (float)steps);
                if (j % density == 0) trail.Add(p);
                Vector2Int center = Vector2Int.RoundToInt((p - (Vector2)bounds.min) * density);
                for (int y = -8; y <= 8; y++)
                for (int x = -8; x <= 8; x++)
                {
                    int index = (center.y + y) * width + center.x + x;
                    if (pixels[index].a != 0 || x * x + y * y > random.Next(22, 52)) continue;
                    byte tone = (byte)random.Next(132, 155);
                    pixels[index] = new Color32(tone, (byte)(tone - 14), (byte)(tone - 45), 255);
                }
            }
        }
        Place(label, MakeSprite(pixels, width, height, density), bounds.center, -980);
    }

    private Sprite MakeSprite(Color32[] pixels, int width, int height, int density)
    {
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        var sprite = Sprite.Create(texture, new Rect(0, 0, width, height), Vector2.one * 0.5f, density, 0, SpriteMeshType.FullRect);
        generated.Add(sprite);
        generated.Add(texture);
        return sprite;
    }

    private void OnDestroy()
    {
        foreach (var asset in generated) Destroy(asset);
    }
}
