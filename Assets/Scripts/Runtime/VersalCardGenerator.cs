using UnityEngine;
using System.IO;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Linq;


public class VersalCardGenerator
{
    private const int MaxEffectLines = 6;
    private const float MinEffectHorizontalScale = 0.1f;
    private const int EffectFitIterations = 12;

    private Vector2 cardSize = new Vector2(1125, 1575); // width x height in pixels
    private List<CardData> cardDataList = new List<CardData>();

    private GameObject unitCardPrefab;
    private GameObject spellCardPrefab;

    private RarityColorMap rarityColorMap;
    private AffinityMap affinityMap;

    public void SetMaps(RarityColorMap rcMap, AffinityMap aMap)
    {
        rarityColorMap = rcMap;
        affinityMap = aMap;
    }


    public VersalCardGenerator(GameObject unitPrefab, GameObject spellPrefab, Vector2 cardSize)
    {
        this.unitCardPrefab = unitPrefab;
        this.spellCardPrefab = spellPrefab;
        this.cardSize = cardSize;
    }

    // Generate individual cards
    public void GenerateCards(string csvPath, string imageFolder, string outputFolder)
    {
        if (!File.Exists(csvPath))
        {
            Debug.LogError("CSV file not found: " + csvPath);
            return;
        }

        ParseCSV(csvPath);

        foreach (var card in cardDataList)
        {
            GameObject prefab = (card.type.Equals("Unit", System.StringComparison.OrdinalIgnoreCase)) ? unitCardPrefab : spellCardPrefab;
            string imagePath = Path.Combine(imageFolder, GetSafeFileName(card.name) + ".png");
            Sprite sprite = LoadSprite(imagePath);
            RenderCardToPNG(prefab, card, sprite, Path.Combine(outputFolder, GetSafeFileName(card.name) + ".png"));
        }

        Debug.Log("Individual cards generated successfully!");
    }

    // Generate sheets (3x3 hardcoded)
    public void GenerateSheets(string csvPath, string imageFolder, string outputFolder)
    {
        if (!File.Exists(csvPath))
        {
            Debug.LogError("CSV file not found: " + csvPath);
            return;
        }

        ParseCSV(csvPath);

        int cardsPerRow = 3;
        int cardsPerColumn = 3;

        int sheetWidth = cardsPerRow * (int)cardSize.x;
        int sheetHeight = cardsPerColumn * (int)cardSize.y;

        int sheetIndex = 0;
        Texture2D sheet = CreateEmptySheet(sheetWidth, sheetHeight);

        for (int i = 0; i < cardDataList.Count; i++)
        {
            int row = (i / cardsPerRow) % cardsPerColumn;
            int col = i % cardsPerRow;

            if (i > 0 && i % (cardsPerRow * cardsPerColumn) == 0)
            {
                SaveSheet(sheet, outputFolder, sheetIndex);
                sheetIndex++;

                sheet = CreateEmptySheet(sheetWidth, sheetHeight);
                row = 0;
                col = 0;
            }

            CardData card = cardDataList[i];
            GameObject prefab = (card.type.Equals("Unit", System.StringComparison.OrdinalIgnoreCase)) ? unitCardPrefab : spellCardPrefab;
            Sprite sprite = LoadSprite(Path.Combine(imageFolder, GetSafeFileName(card.name) + ".png"));
            Texture2D cardTex = RenderCardTexture(prefab, card, sprite);

            PasteCardIntoSheet(sheet, cardTex, col, row, cardsPerColumn);
            UnityEngine.Object.DestroyImmediate(cardTex);
        }

        SaveSheet(sheet, outputFolder, sheetIndex);
        Debug.Log("Card sheets generated successfully!");
    }

    // ---------------- Helper Functions ----------------

    private void ParseCSV(string csvPath)
    {
        cardDataList.Clear();
        string[] rows = File.ReadAllLines(csvPath);

        for (int i = 1; i < rows.Length; i++) // skip header row
        {
            List<string> cols = new List<string>();
            foreach (Match m in Regex.Matches(rows[i], @"(?:^|,)(?:""(?<val>[^""]*)""|(?<val>[^,]*))"))
            {
                cols.Add(m.Groups["val"].Value.Trim());
            }

            // Ensure we have at least 10 columns (Name, Level, Traits, Effect, Attack, Defense, Subtype, Condition, Rarity, Type)
            if (cols.Count < 10) continue;

            CardData card = new CardData
            {
                name = cols[0],
                level = cols[1],
                traits = cols[2].Replace(" ", ";"), // optional: convert spaces to semicolons
                effect = cols[3],
                attack = int.TryParse(cols[4], out int atk) ? atk : 0,
                defense = int.TryParse(cols[5], out int def) ? def : 0,
                condition = cols[6],
                subtype = cols[7],
                affinity = cols[8],
                rarity = int.TryParse(cols[9], out int r) ? r : 1, // default rarity 1 if missing
                type = cols[10]
            };

            cardDataList.Add(card);
        }
    }

    private string GetSafeFileName(string fileName)
    {
        string safeFileName = fileName.Replace(":", "");
        return safeFileName;
        var invalidChars = Path.GetInvalidFileNameChars();

        return new string(fileName
            .Where(ch => !invalidChars.Contains(ch))
            .ToArray());
    }

    private Sprite LoadSprite(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }
        byte[] bytes = File.ReadAllBytes(path);
        Texture2D tex = new Texture2D(2, 2);
        tex.LoadImage(bytes);
        return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
    }

    private Texture2D RenderCardTexture(GameObject prefab, CardData card, Sprite sprite)
    {
        // Instantiate prefab
        GameObject instance = UnityEngine.Object.Instantiate(prefab);

        // Step 1: Setup Prefab
        SetupPrefab(instance, cardSize, sprite);

        // Step 2: Apply rarity colors
        ApplyRarityColors(card);

        // Step 3: Apply rarity colors
        ApplyAffinty(card);

        // Step 4: Assign text fields (with squish logic)
        AssignTextFields(instance, card);

        // Step 5: Setup temporary camera
        Camera cam = SetupCamera(cardSize);

        // Step 6: Render to texture
        Texture2D tex = RenderToTexture(cam, cardSize);

        // Step 7: Cleanup objects
        Cleanup(cam, instance);

        return tex;
    }

    private void SetupPrefab(GameObject instance, Vector2 cardSize, Sprite sprite)
    {
        // Ensure canvas exists
        Canvas canvas = instance.GetComponent<Canvas>() ?? instance.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;

        // RectTransform setup
        RectTransform rt = instance.GetComponent<RectTransform>() ?? instance.AddComponent<RectTransform>();
        rt.sizeDelta = cardSize;
        rt.pivot = new Vector2(0, 0);
        rt.localScale = Vector3.one;
        rt.position = Vector3.zero;

        // Assign main sprite (if any)
        GameObject imgObject = GameObject.Find("CardImage");
        UnityEngine.UI.Image img = imgObject.GetComponentInChildren<UnityEngine.UI.Image>();
        if (img != null && sprite != null)
        {
            img.sprite = sprite;
        }
    }

    private void ApplyRarityColors(CardData card)
    {
        if (rarityColorMap == null) return;

        if (!rarityColorMap.TryGetColors(card.rarity, out RarityColor colors)) return;

        // Find the rarity border object
        GameObject borderGO = GameObject.Find("RarityBorder");
        if (borderGO == null)
        {
            Debug.LogWarning($"RarityBorder not found on prefab instance for card {card.name}");
            return;
        }

        if (borderGO.TryGetComponent(out UnityEngine.UI.Image borderImage))
        {
            borderImage.color = colors.primary;
        }
        else
        {
            Debug.LogWarning($"RarityBorder has no Image component on card {card.name}");
        }
    }

    private void ApplyAffinty(CardData card)
    {
        if (affinityMap == null) return;

        AffinityData data = affinityMap.GetAffinity(card.affinity);

        // Find the affinity background object
        GameObject affinityBack = GameObject.Find("AffinityBack");
        if (affinityBack == null)
        {
            Debug.LogWarning($"AffinityBack not found on prefab instance for card {card.name}");
            return;
        }

        //we don't actually change the affinity back drop color, but here is how we would do it if we did.
        /*if (affinityBack.TryGetComponent(out UnityEngine.UI.Image affinityBackImage))
        {
            affinityBackImage.color = data.backdropColor;
        }
        else
        {
            Debug.LogWarning($"AffinityBack has no Image component on card {card.name}");
        }*/

        // Find the affinity symbol object
        GameObject affinitySymbol = GameObject.Find("AffinitySymbol");
        if (affinitySymbol == null)
        {
            Debug.LogWarning($"AffinitySymbol not found on prefab instance for card {card.name}");
            return;
        }

        if (affinitySymbol.TryGetComponent(out UnityEngine.UI.Image affinitySymbolImage))
        {
            affinitySymbolImage.sprite = data.symbolSprite;
        }
        else
        {
            Debug.LogWarning($"AffinitySymbol has no Image component on card {card.name}");
        }
    }


    private void AssignTextFields(GameObject instance, CardData card)
    {
        TMPro.TextMeshProUGUI[] texts = instance.GetComponentsInChildren<TMPro.TextMeshProUGUI>();
        foreach (var t in texts)
        {
            string lowerName = t.name.ToLower();
            string fieldText = "";

            if (lowerName.Contains("name")) fieldText = card.name;
            else if (lowerName.Contains("description") || lowerName.Contains("effect")) fieldText = card.effect;
            else if (lowerName.Contains("attack")) fieldText = $"{card.attack.ToString()} ATT";
            else if (lowerName.Contains("defense")) fieldText = $"{card.defense.ToString()} DEF";
            else if (lowerName.Contains("level")) fieldText = card.level;
            else if (lowerName.Contains("condition")) fieldText = card.condition.ToString();
            else if (lowerName.Contains("tags") || lowerName.Contains("traits"))
                fieldText = string.Join(", ", card.traits.Split(';'));
            else if (lowerName.Contains("spelltype") || lowerName.Contains("subtype"))
            {
                string typeString = card.subtype;
                fieldText = string.IsNullOrEmpty(typeString) ? "?" : typeString[0].ToString();
            }
            else
            {
                continue;
            }

            t.text = fieldText;
            bool isEffectText = lowerName.Contains("description") || lowerName.Contains("effect");
            if (isEffectText)
            {
                t.ForceMeshUpdate();
                Debug.Log($"Card '{card.name}' effect text '{t.name}' starts at {t.textInfo.lineCount} lines.");

                if (FitEffectTextToLineLimit(t, card.name))
                {
                    t.ForceMeshUpdate();
                    Debug.Log($"Card '{card.name}' effect text '{t.name}' ends at {t.textInfo.lineCount} lines (horizontal scale {t.rectTransform.localScale.x:F3}).");
                    continue;
                }
            }

            if (t.GetComponent<DoNotSquish>() != null)
            {
                if (isEffectText)
                {
                    Debug.Log($"Card '{card.name}' effect text '{t.name}' remains at {t.textInfo.lineCount} lines and keeps its original width because DoNotSquish is attached.");
                }
                continue;
            }

            // Squish width but preserve height
            float preferredWidth = t.preferredWidth;
            float maxWidth = t.rectTransform.rect.width;
            t.rectTransform.localScale = (preferredWidth > maxWidth) ? new Vector3(maxWidth / preferredWidth, 1f, 1f) : Vector3.one;

            if (isEffectText)
            {
                t.ForceMeshUpdate();
                Debug.Log($"Card '{card.name}' effect text '{t.name}' ends at {t.textInfo.lineCount} lines (horizontal scale {t.rectTransform.localScale.x:F3}).");
            }
        }
    }

    private bool FitEffectTextToLineLimit(TMPro.TextMeshProUGUI text, string cardName)
    {
        RectTransform rectTransform = text.rectTransform;
        float originalWidth = rectTransform.rect.width;
        Vector3 originalScale = rectTransform.localScale;

        text.ForceMeshUpdate();
        if (text.textInfo.lineCount <= MaxEffectLines)
        {
            return false;
        }

        if (originalWidth <= 0f)
        {
            Debug.LogWarning($"Effect text for card '{cardName}' has no available width.");
            return true;
        }

        float minScale = MinEffectHorizontalScale;
        float maxScale = 1f;
        SetEffectHorizontalScale(text, rectTransform, originalWidth, originalScale, minScale);

        if (text.textInfo.lineCount > MaxEffectLines)
        {
            Debug.LogWarning($"Effect text for card '{cardName}' still exceeds {MaxEffectLines} lines at the minimum horizontal scale.");
            return true;
        }

        for (int i = 0; i < EffectFitIterations; i++)
        {
            float scale = (minScale + maxScale) * 0.5f;
            SetEffectHorizontalScale(text, rectTransform, originalWidth, originalScale, scale);

            if (text.textInfo.lineCount <= MaxEffectLines)
            {
                minScale = scale;
            }
            else
            {
                maxScale = scale;
            }
        }

        SetEffectHorizontalScale(text, rectTransform, originalWidth, originalScale, minScale);
        return true;
    }

    private static void SetEffectHorizontalScale(
        TMPro.TextMeshProUGUI text,
        RectTransform rectTransform,
        float originalWidth,
        Vector3 originalScale,
        float horizontalScale)
    {
        rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, originalWidth / horizontalScale);
        rectTransform.localScale = new Vector3(
            originalScale.x * horizontalScale,
            originalScale.y,
            originalScale.z);
        text.ForceMeshUpdate();
    }


    private Camera SetupCamera(Vector2 cardSize)
    {
        Camera cam = new GameObject("TempCam").AddComponent<Camera>();
        cam.orthographic = true;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.clear;
        cam.orthographicSize = cardSize.y / 2f;
        cam.transform.position = new Vector3(cardSize.x / 2f, cardSize.y / 2f, -10f);
        return cam;
    }

    private Texture2D RenderToTexture(Camera cam, Vector2 cardSize)
    {
        RenderTexture rtTex = new RenderTexture((int)cardSize.x, (int)cardSize.y, 24);
        cam.targetTexture = rtTex;
        cam.Render();

        RenderTexture.active = rtTex;
        Texture2D tex = new Texture2D((int)cardSize.x, (int)cardSize.y, TextureFormat.RGBA32, false);
        tex.ReadPixels(new Rect(0, 0, rtTex.width, rtTex.height), 0, 0);
        tex.Apply();

        RenderTexture.active = null;
        cam.targetTexture = null;

        UnityEngine.Object.DestroyImmediate(rtTex);
        return tex;
    }

    private void Cleanup(Camera cam, GameObject instance)
    {
        UnityEngine.Object.DestroyImmediate(cam.gameObject);
        UnityEngine.Object.DestroyImmediate(instance);
    }



    private void RenderCardToPNG(GameObject prefab, CardData card, Sprite sprite, string path)
    {
        Texture2D tex = RenderCardTexture(prefab, card, sprite);
        File.WriteAllBytes(path, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
    }

    private Texture2D CreateEmptySheet(int width, int height)
    {
        Texture2D sheet = new Texture2D(width, height, TextureFormat.RGBA32, false);
        Color32[] emptyPixels = new Color32[width * height];
        for (int i = 0; i < emptyPixels.Length; i++) emptyPixels[i] = new Color32(0, 0, 0, 0);
        sheet.SetPixels32(emptyPixels);
        return sheet;
    }

    private void PasteCardIntoSheet(Texture2D sheet, Texture2D cardTex, int col, int row, int cardsPerColumn)
    {
        for (int x = 0; x < cardTex.width; x++)
        {
            for (int y = 0; y < cardTex.height; y++)
            {
                Color pixel = cardTex.GetPixel(x, y);
                sheet.SetPixel(col * cardTex.width + x, (cardsPerColumn - 1 - row) * cardTex.height + y, pixel);
            }
        }
    }

    private void SaveSheet(Texture2D sheet, string folder, int index)
    {
        string path = Path.Combine(folder, "Sheet_" + (index + 1) + ".png");
        File.WriteAllBytes(path, sheet.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(sheet);
        Debug.Log("Saved sheet: " + path);
    }
}
