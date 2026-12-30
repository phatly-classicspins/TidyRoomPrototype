using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Views
{
    /// <summary>How one booster tile looks right now. Every text is localized by the controller.</summary>
    public struct BoosterTileVisual
    {
        /// <summary>Not null: the tile is locked and shows this under the padlock ("Lv 6").</summary>
        public string Locked;
        /// <summary>Not null: the count on the red badge. Null with <see cref="Locked"/> null: none left, a green "+".</summary>
        public string Badge;
        /// <summary>The booster is at work (the Hint circle is up): the tile breathes.</summary>
        public bool Active;
    }

    /// <summary>The size (1 the usual) and height (canvas units up from the usual place) of the boxes, the tray and the boosters.</summary>
    public struct BoardLayoutVisual
    {
        public float BoxScale, BoxLift, TrayScale, TrayLift, BoosterScale, BoosterLift;
    }

    /// <summary>
    /// The three booster tiles under the room (designer GDD 1.5 / 3.4): Hint, Magnet, Extra Basket, in that order. Built in code
    /// under the board's safe area, drawn with <see cref="BoosterArt"/> until the boosters have painted art. It shows what it is
    /// given and relays a press as the tile's index.
    /// </summary>
    [Serializable] internal sealed class BoosterBarSkin { public Sprite[] Backgrounds = Array.Empty<Sprite>(); public Sprite[] Icons = Array.Empty<Sprite>(); public Sprite LockedBackground, Padlock, CountBadge, PlusBadge; public TMP_FontAsset LockedFont; public Material LockedMaterial; }

    internal sealed class BoosterBar
    {
        public const float Height = 176f;   // the strip the room gives up above the bottom banner
        private const float Tile = 148f, Step = 212f, Icon = 112f, BadgeSize = 58f, Bottom = 16f;

        private readonly RectTransform _root;
        private readonly Sprite[] _normalBackgrounds = new Sprite[3];
        private readonly Sprite _lockedBackground;
        private readonly bool _customSkin;
        private readonly Image[] _tiles = new Image[3];
        private readonly Image[] _icons = new Image[3];
        private readonly GameObject[] _locks = new GameObject[3];
        private readonly TextMeshProUGUI[] _levels = new TextMeshProUGUI[3];
        private readonly TextMeshProUGUI[] _lockTitles = new TextMeshProUGUI[3];
        private readonly Image[] _badges = new Image[3];
        private readonly TextMeshProUGUI[] _counts = new TextMeshProUGUI[3];
        private readonly GameObject[] _plus = new GameObject[3];
        private readonly bool[] _active = new bool[3];

        public BoosterBar(RectTransform parent, int siblingIndex, TMP_FontAsset font, Material fontMaterial, Action<int> pressed, BoosterBarSkin art = null)
        {
            _customSkin = art != null; _lockedBackground = art?.LockedBackground;
            _root = Node("Boosters", parent);
            _root.anchorMin = _root.anchorMax = _root.pivot = new Vector2(0.5f, 0f);
            _root.sizeDelta = new Vector2(3 * Step, Height);
            _root.SetSiblingIndex(siblingIndex);
            for (int i = 0; i < 3; i++)
            {
                int index = i;
                var bunny = Resources.LoadAll<Sprite>("BunnyBurrowUI");
                var skin = System.Array.Find(bunny, s => s.name == "Booster" + i);
                var tile = Image($"Booster{i}", _root, skin != null ? skin : BoosterArt.Tile, Vector2.zero, Tile);
                tile.rectTransform.anchorMin = tile.rectTransform.anchorMax = new Vector2(0.5f, 0f);   // up from the bar's foot
                tile.rectTransform.anchoredPosition = new Vector2((i - 1) * Step, Bottom + Tile / 2f);
                tile.raycastTarget = true;
                var button = tile.gameObject.AddComponent<Button>();
                button.transition = Selectable.Transition.None;
                button.onClick.AddListener(() => pressed?.Invoke(index));
                ClickSound.Ensure(button);
                _tiles[i] = tile;
                _normalBackgrounds[i] = tile.sprite;
                if(art != null && i < art.Backgrounds.Length && art.Backgrounds[i] != null) _normalBackgrounds[i] = tile.sprite = art.Backgrounds[i];
                _icons[i] = Image("Icon", tile.rectTransform, BoosterArt.Icon(i), new Vector2(0f, 6f), Icon);
                _icons[i].enabled = skin == null;
                if(art != null){_icons[i].enabled=i < art.Icons.Length && art.Icons[i] != null;if(_icons[i].enabled)_icons[i].sprite=art.Icons[i];}

                var locked = Node("Locked", tile.rectTransform);
                Image("Padlock", locked, art?.Padlock != null ? art.Padlock : BoosterArt.Padlock, new Vector2(0f, 14f), 72f);
                _levels[i] = Text("Level", locked, font, fontMaterial, new Vector2(0f, -44f), new Vector2(Tile, 44f), 32f);
                _locks[i] = locked.gameObject;

                _badges[i] = Image("Badge", tile.rectTransform, art?.CountBadge != null ? art.CountBadge : BoosterArt.CountBadge, new Vector2(Tile / 2f - 12f, Tile / 2f - 12f), BadgeSize);
                _counts[i] = Text("Count", _badges[i].rectTransform, font, fontMaterial, Vector2.zero, new Vector2(BadgeSize, BadgeSize), 32f);
                _plus[i] = Image("Plus", tile.rectTransform, art?.PlusBadge != null ? art.PlusBadge : BoosterArt.PlusBadge, new Vector2(Tile / 2f - 12f, Tile / 2f - 12f), BadgeSize).gameObject;
                if(_customSkin){
                    var corner=new Vector2(i==0?33f:52f,i==0?-33f:-52f);
                    _badges[i].rectTransform.anchoredPosition=corner;
                    ((RectTransform)_plus[i].transform).anchoredPosition=corner;
                    var pad=(RectTransform)locked.Find("Padlock");pad.anchoredPosition=new Vector2(57f,-25f);pad.sizeDelta=Vector2.one*52f;
                    var lockFont=art.LockedFont != null ? art.LockedFont : font;
                    var lockMaterial=art.LockedMaterial != null ? art.LockedMaterial : fontMaterial;
                    _lockTitles[i]=Text("LockTitle",locked,lockFont,lockMaterial,new Vector2(-4f,35f),new Vector2(Tile,40f),30f);
                    _levels[i].font=lockFont;_levels[i].fontSharedMaterial=lockMaterial;
                    _levels[i].fontSize=70f;_levels[i].rectTransform.anchoredPosition=new Vector2(-3f,-12f);_levels[i].rectTransform.sizeDelta=new Vector2(Tile,90f);
                    foreach(var label in new[]{_lockTitles[i],_levels[i]}){
                        label.fontStyle=FontStyles.Normal;label.enableAutoSizing=false;label.enableVertexGradient=true;
                        label.color=Color.white;label.colorGradient=new VertexGradient(new Color(1f,1f,.94f),new Color(1f,1f,.94f),new Color(.84f,.87f,.76f),new Color(.84f,.87f,.76f));
                        label.UpdateMeshPadding();
                    }
                }
            }
        }

        /// <summary>Sit <paramref name="bottom"/> units above the safe bottom (the ad banner's top when one shows).</summary>
        public void SetBottom(float bottom, float scale)
        {
            _root.anchoredPosition = new Vector2(0f, bottom);
            _root.localScale = new Vector3(scale, scale, 1f);
        }

        public void Set(BoosterTileVisual[] tiles)
        {
            for (int i = 0; i < _tiles.Length; i++)
            {
                var t = i < tiles.Length ? tiles[i] : new BoosterTileVisual { Locked = string.Empty };
                bool locked = t.Locked != null;
                if(_customSkin)_tiles[i].sprite=locked && _lockedBackground != null ? _lockedBackground : _normalBackgrounds[i];
                _tiles[i].color = !_customSkin && _icons[i].enabled ? (locked ? DesignTokens.BoosterTileLocked : DesignTokens.BoosterTile) : Color.white;
                _icons[i].gameObject.SetActive(!locked);
                _locks[i].SetActive(locked);
                if (locked) {
                    if(_customSkin){
                        var value=t.Locked.Trim();int split=value.LastIndexOf((char)32);
                        _lockTitles[i].text=split>=0?value.Substring(0,split):string.Empty;
                        _levels[i].text=split>=0?value.Substring(split+1):value;
                    }else _levels[i].text=t.Locked;
                }
                _badges[i].gameObject.SetActive(!locked && t.Badge != null);
                if (t.Badge != null) _counts[i].text = t.Badge;
                _plus[i].SetActive(!locked && t.Badge == null && (_icons[i].enabled || _customSkin));
                _active[i] = t.Active;
                if (!t.Active) _tiles[i].rectTransform.localScale = Vector3.one;
            }
        }

        /// <summary>A tile as a world-space rectangle (what the tutorial's spotlight takes).</summary>
        public Rect TileRect(int index)
        {
            var corners = new Vector3[4];
            _tiles[index].rectTransform.GetWorldCorners(corners);
            return Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
        }

        /// <summary>Per frame: an active tile breathes.</summary>
        public void Tick(float time)
        {
            for (int i = 0; i < _tiles.Length; i++)
                if (_active[i]) _tiles[i].rectTransform.localScale = Vector3.one * (1f + 0.06f * (0.5f + 0.5f * Mathf.Sin(time * 7f)));
        }

        // â”€â”€ building â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

        private static RectTransform Node(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = Vector2.zero;
            return rect;
        }

        private static Image Image(string name, Transform parent, Sprite sprite, Vector2 at, float size)
        {
            var rect = Node(name, parent);
            rect.sizeDelta = new Vector2(size, size);
            rect.anchoredPosition = at;
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.preserveAspect = true;
            image.raycastTarget = false;
            return image;
        }

        private static TextMeshProUGUI Text(string name, Transform parent, TMP_FontAsset font, Material material, Vector2 at, Vector2 size, float fontSize)
        {
            var rect = Node(name, parent);
            rect.sizeDelta = size;
            rect.anchoredPosition = at;
            var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            text.font = font;
            if (material != null) text.fontSharedMaterial = material;
            text.fontSize = fontSize;
            text.color = DesignTokens.OnColor;
            text.alignment = TextAlignmentOptions.Center;
            text.enableWordWrapping = false;
            text.raycastTarget = false;
            return text;
        }
    }

    /// <summary>
    /// The booster pictures, drawn once from signed distances (the same way the stand-in items are): a tile, the three icons, the
    /// badges and a padlock. Stand-ins until the art comes (GDD 3.4: a magnifying glass, a horseshoe magnet, a basket with a plus).
    /// </summary>
    internal static partial class BoosterArt
    {
        private static Sprite _tile, _countBadge, _plusBadge, _padlock;
        private static readonly Sprite[] Icons = new Sprite[3];

        private static readonly Color Line = DesignTokens.Ink;

        public static Sprite Tile => _tile ??= Paint(160, p =>
        {
            p.Fill((x, y) => Box(x, y, 0f, -3f, 76f, 75f, 30f), new Color(0.72f, 0.72f, 0.72f));   // the lip under the face
            p.Fill((x, y) => Box(x, y, 0f, 4f, 76f, 74f, 30f), Color.white);
            p.Fill((x, y) => Box(x, y, 0f, 42f, 62f, 26f, 22f), new Color(1f, 1f, 1f, 0.35f));       // the shine on top
        });

        public static Sprite CountBadge => _countBadge ??= Paint(64, p =>
        {
            p.Fill((x, y) => Circle(x, y, 0f, 0f, 30f), Color.white);
            p.Fill((x, y) => Circle(x, y, 0f, 0f, 25f), DesignTokens.BoosterBadge);
        });

        public static Sprite PlusBadge => _plusBadge ??= Paint(64, p =>
        {
            p.Fill((x, y) => Circle(x, y, 0f, 0f, 30f), Color.white);
            p.Fill((x, y) => Circle(x, y, 0f, 0f, 25f), DesignTokens.BoosterPlus);
            p.Fill((x, y) => Math.Min(Box(x, y, 0f, 0f, 14f, 4.5f, 2f), Box(x, y, 0f, 0f, 4.5f, 14f, 2f)), Color.white);
        });

        public static Sprite Padlock => _padlock ??= Paint(96, p =>
        {
            Func<float, float, float> shackle = (x, y) => Math.Max(Math.Abs(Circle(x, y, 0f, 10f, 22f)) - 6f, -(y - 4f));
            Func<float, float, float> body = (x, y) => Box(x, y, 0f, -14f, 32f, 24f, 8f);
            p.Outline(shackle, 4f, Line);
            p.Outline(body, 4f, Line);
            p.Fill(shackle, DesignTokens.Hex("C9D1DA"));
            p.Fill(body, DesignTokens.Hex("8C96A3"));
            p.Fill((x, y) => Circle(x, y, 0f, -10f, 6f), Line);
        });

        private static Sprite _lid, _star, _bow;

        /// <summary>The bow on each item of a tied pair.</summary>
        public static Sprite Bow => _bow ??= Paint(96, p =>
        {
            Func<float, float, float> loops = (x, y) => Math.Max(Math.Abs(x) - 40f, Math.Abs(y - 6f) - (4f + 0.42f * Math.Abs(x)));
            Func<float, float, float> tails = (x, y) => Math.Min(Rod(x, y, -4f, 0f, -20f, -32f, 7f), Rod(x, y, 4f, 0f, 20f, -32f, 7f));
            Func<float, float, float> knot = (x, y) => Circle(x, y, 0f, 5f, 11f);
            var edge = DesignTokens.Hex("8E1F3C");
            p.Outline(tails, 4f, edge);
            p.Fill(tails, DesignTokens.Ribbon);
            p.Outline(loops, 4f, edge);
            p.Fill(loops, DesignTokens.Ribbon);
            p.Fill((x, y) => Math.Max(Math.Abs(Math.Abs(x) - 26f) - 9f, Math.Abs(y - 6f) - 5f), DesignTokens.RibbonShine);
            p.Outline(knot, 4f, edge);
            p.Fill(knot, DesignTokens.Ribbon);
        });

        /// <summary>The wooden lid on a locked tray place.</summary>
        public static Sprite Lid => _lid ??= Paint(96, p =>
        {
            p.Fill((x, y) => Box(x, y, 0f, 0f, 47f, 47f, 12f), DesignTokens.Hex("784A28"));
            p.Fill((x, y) => Box(x, y, 0f, 0f, 42f, 42f, 8f), DesignTokens.Hex("D18F4A"));
            for (int plank = -1; plank <= 1; plank += 2)
            {
                float at = plank * 14f;
                p.Fill((x, y) => Box(x, y, 0f, at, 42f, 1.8f, 1f), DesignTokens.Hex("A5682F"));
            }
            p.Fill((x, y) => Box(x, y, 0f, 36f, 38f, 3f, 2f), DesignTokens.Hex("F0BA78"));
        });

        /// <summary>What flies from a cleared box to a locked place.</summary>
        public static Sprite Star => _star ??= Paint(64, p =>
        {
            Func<float, float, float> star = (x, y) =>
            {
                float turn = Mathf.Repeat(Mathf.Atan2(x, y), Mathf.PI * 0.4f) - Mathf.PI * 0.2f;   // one of five points
                return Mathf.Sqrt(x * x + y * y) - Mathf.Lerp(12f, 26f, Mathf.Abs(turn) / (Mathf.PI * 0.2f));
            };
            p.Outline(star, 3f, DesignTokens.Hex("B8651B"));
            p.Fill(star, DesignTokens.Hex("FFD84A"));
        });

        /// <summary>0 Hint, 1 Magnet, 2 Extra Basket.</summary>
        private static BoosterIconSet _iconSet;
        public static Sprite Icon(int booster)
        {
            if (_iconSet == null) _iconSet = Resources.Load<BoosterIconSet>("BunnyBoosterIcons");
            var authored = _iconSet != null ? _iconSet.Icon(booster) : null;
            return authored != null ? authored : (Icons[booster] ??= booster == 0 ? Hint() : booster == 1 ? Magnet() : Basket());
        }

        private static Sprite Hint() => Paint(128, p =>
        {
            Func<float, float, float> handle = (x, y) => Rod(x, y, 16f, -16f, 44f, -44f, 10f);
            Func<float, float, float> lens = (x, y) => Circle(x, y, -10f, 10f, 38f);
            p.Outline(handle, 4f, Line);
            p.Outline(lens, 4f, Line);
            p.Fill(handle, DesignTokens.Hex("9A5B2E"));
            p.Fill(lens, DesignTokens.Hex("F2A93B"));
            p.Fill((x, y) => Circle(x, y, -10f, 10f, 28f), DesignTokens.Hex("C9F3FF"));
            p.Fill((x, y) => Circle(x, y, -22f, 22f, 8f), new Color(1f, 1f, 1f, 0.9f));
        });

        private static Sprite Magnet() => Paint(128, p =>
        {
            Func<float, float, float> arc = (x, y) => Math.Max(Math.Abs(Circle(x, y, 0f, -4f, 33f)) - 15f, y + 4f);
            Func<float, float, float> arms = (x, y) => Math.Min(Box(x, y, -33f, 18f, 15f, 22f, 0f), Box(x, y, 33f, 18f, 15f, 22f, 0f));
            Func<float, float, float> body = (x, y) => Math.Min(arc(x, y), arms(x, y));
            p.Outline(body, 4f, Line);
            p.Fill(body, DesignTokens.Hex("E8463C"));
            p.Fill((x, y) => Math.Max(arms(x, y), 26f - y), DesignTokens.Hex("E6EEF5"));   // the silver tips
            p.Fill((x, y) => Math.Max(Math.Abs(Circle(x, y, 0f, -4f, 33f)) - 4f, Math.Max(y + 4f, -x - 8f)), new Color(1f, 1f, 1f, 0.35f));
        });

        private static Sprite Basket() => Paint(128, p =>
        {
            // a wicker basket, wider at the mouth than at the foot, so it never reads as the padlock of a locked tile
            const float cx = -6f, top = -2f, foot = -48f, mouthHalf = 48f, footHalf = 32f;
            const float slope = (mouthHalf - footHalf) / (top - foot), norm = 1.0308f;   // sqrt(1 + slopeÂ²)
            Func<float, float, float> body = (x, y) =>
                Math.Max(Math.Max(y - top, foot - y), (Math.Abs(x - cx) - (footHalf + (y - foot) * slope)) / norm) - 4f;
            Func<float, float, float> rim = (x, y) => Box(x, y, cx, top + 2f, mouthHalf + 4f, 7f, 6f);
            Func<float, float, float> handle = (x, y) => Math.Max(Math.Abs(Circle(x, y, cx, top + 4f, 38f)) - 4.5f, top + 6f - y);
            p.Outline(handle, 4f, Line);
            p.Outline(body, 4f, Line);
            p.Outline(rim, 4f, Line);
            p.Fill(handle, DesignTokens.Hex("A96B32"));
            p.Fill(body, DesignTokens.Hex("C98A4B"));
            for (int slat = -3; slat <= 3; slat++)   // the upright canes, leaning with the sides
            {
                float s = slat;
                p.Fill((x, y) => Math.Max(body(x, y) + 5f, Math.Abs(x - cx - s * (11f + (y - foot) * slope / 3.2f)) - 2f), DesignTokens.Hex("A96B32"));
            }
            for (int row = 0; row < 2; row++)        // the woven bands across them
            {
                float cy = -18f - row * 16f;
                p.Fill((x, y) => Math.Max(body(x, y) + 5f, Math.Abs(y - cy) - 3.5f), DesignTokens.Hex("E3AE72"));
            }
            p.Fill(rim, DesignTokens.Hex("8A5426"));
            p.Fill((x, y) => Math.Max(rim(x, y) + 3f, top + 3f - y), new Color(1f, 1f, 1f, 0.3f));   // the shine along the rim
            Func<float, float, float> badge = (x, y) => Circle(x, y, 40f, 38f, 20f);
            p.Outline(badge, 4f, Line);
            p.Fill(badge, DesignTokens.BoosterPlus);
            p.Fill((x, y) => Math.Min(Box(x, y, 40f, 38f, 12f, 4f, 2f), Box(x, y, 40f, 38f, 4f, 12f, 2f)), Color.white);
        });

        /// <summary>The Hint's dim around its hole: dark but for a soft round hole whose diameter is <see cref="DimHoleShare"/> of
        /// the side. Drawn once; the room sizes it to the circle and lays plain dark sheets around it.</summary>
        public const float DimHoleShare = 0.5f;
        private static Sprite _dimHole, _areaRing;
        public static Sprite DimHole => _dimHole ??= Paint(256, p => p.Fill((x, y) => -Circle(x, y, 0f, 0f, 64f), Color.white, 10f));

        /// <summary>The ring on the Hint circle's edge; its stroke sits at <see cref="AreaRingShare"/> of the sprite's width.</summary>
        public const float AreaRingShare = 236f / 256f;
        public static Sprite AreaRing => _areaRing ??= Paint(256, p =>
        {
            p.Fill((x, y) => Math.Abs(Circle(x, y, 0f, 0f, 118f)) - 9f, new Color(0.45f, 0.85f, 1f, 0.55f), 6f);   // the glow
            p.Fill((x, y) => Math.Abs(Circle(x, y, 0f, 0f, 118f)) - 4.5f, Color.white);
        });

        // â”€â”€ distances (pixels, origin in the middle, y up; negative = inside) â”€â”€â”€â”€â”€

        private static float Circle(float x, float y, float cx, float cy, float r) => Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) - r;

        private static float Box(float x, float y, float cx, float cy, float hw, float hh, float r)
        {
            float qx = Math.Abs(x - cx) - hw + r, qy = Math.Abs(y - cy) - hh + r;
            return Mathf.Sqrt(Mathf.Max(qx, 0f) * Mathf.Max(qx, 0f) + Mathf.Max(qy, 0f) * Mathf.Max(qy, 0f)) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
        }

        private static float Rod(float x, float y, float ax, float ay, float bx, float by, float r)
        {
            float px = x - ax, py = y - ay, dx = bx - ax, dy = by - ay;
            float t = Mathf.Clamp01((px * dx + py * dy) / (dx * dx + dy * dy));
            return Mathf.Sqrt((px - dx * t) * (px - dx * t) + (py - dy * t) * (py - dy * t)) - r;
        }

        private static Sprite Paint(int size, Action<Painter> draw)
        {
            var painter = new Painter(size);
            draw(painter);
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "BoosterArt" };
            texture.SetPixels(painter.Pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
        }

        private sealed class Painter
        {
            private readonly int _size;
            public readonly Color[] Pixels;

            public Painter(int size)
            {
                _size = size;
                Pixels = new Color[size * size];
            }

            /// <summary>Lay <paramref name="color"/> over the picture where <paramref name="shape"/> is inside, its edge
            /// <paramref name="soft"/> pixels wide.</summary>
            public void Fill(Func<float, float, float> shape, Color color, float soft = 1f)
            {
                for (int py = 0; py < _size; py++)
                for (int px = 0; px < _size; px++)
                {
                    float d = shape(px + 0.5f - _size / 2f, py + 0.5f - _size / 2f);
                    float a = Mathf.Clamp01(0.5f - d / soft) * color.a;
                    if (a <= 0f) continue;
                    int i = py * _size + px;
                    var under = Pixels[i];
                    float outA = a + under.a * (1f - a);
                    var rgb = (new Color(color.r, color.g, color.b) * a + new Color(under.r, under.g, under.b) * under.a * (1f - a)) / Mathf.Max(outA, 1e-4f);
                    Pixels[i] = new Color(rgb.r, rgb.g, rgb.b, outA);
                }
            }

            public void Outline(Func<float, float, float> shape, float width, Color color) => Fill((x, y) => shape(x, y) - width, color);
        }
    }
}
