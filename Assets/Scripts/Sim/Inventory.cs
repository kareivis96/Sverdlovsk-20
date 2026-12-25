// Сеточный инвентарь.
using System;
using System.Collections.Generic;

namespace S20.Sim
{
    public sealed class Item
    {
        public string uid; public readonly string id; public readonly ItemDef d;
        public int n = 1, x, y, r, mag; public string magId; public Grid grid; public bool hid;
        /// <summary>Пустой рюкзак свёрнут и занимает 1 × 2 клетки.</summary>
        public bool fold;
        /// <summary>Обвесы по гнёздам Mods.SLOTS или null. Массив не меняют на месте: его делят копии предмета.</summary>
        public string[] mods; ItemDef eff; string[] effOf;
        /// <summary>Характеристики оружия с учётом обвесов.</summary>
        public ItemDef gun { get { if (mods == null) return d; if (effOf != mods) { eff = Mods.Apply(d, mods); effOf = mods; } return eff; } }
        public Item(string id, int n = 1)
        {
            this.id = id; this.n = n; d = Data.items[id]; uid = U.Uid();
            if (d.cat == "pack") grid = new Grid(d.gw, d.gh);
        }
        public Item Copy() => (Item)MemberwiseClone();
        public Item Clone() { var o = Copy(); if (grid != null) o.grid = grid.Clone(); return o; }
        /// <summary>Размер в клетках без поворота.</summary>
        public int BW => fold ? 1 : d.w;
        public int BH => fold ? 2 : d.h;
        public int W => r != 0 ? BH : BW;
        public int H => r != 0 ? BW : BH;
        /// <summary>Свернуть можно только пустой рюкзак.</summary>
        public bool CanFold => d.cat == "pack" && !fold && grid.items.Count == 0;
    }

    public sealed class Grid
    {
        public int w, h; public List<Item> items = new List<Item>();
        public Grid(int w, int h) { this.w = w; this.h = h; }
        public Grid Clone() { var g = new Grid(w, h); foreach (var o in items) g.items.Add(o.Clone()); return g; }
        public Item Find(string uid) { foreach (var o in items) if (o.uid == uid) return o; return null; }

        /// <summary>Предметы, на которые ляжет it, если положить его в эту клетку.</summary>
        public List<Item> Under(Item it, int x, int y, int r)
        {
            int iw = r != 0 ? it.BH : it.BW, ih = r != 0 ? it.BW : it.BH; var l = new List<Item>();
            foreach (var o in items) if (o.uid != it.uid && x < o.x + o.W && x + iw > o.x && y < o.y + o.H && y + ih > o.y) l.Add(o);
            return l;
        }
        public bool Fits(Item it, int x, int y, int r)
        {
            int iw = r != 0 ? it.BH : it.BW, ih = r != 0 ? it.BW : it.BH;
            if (x < 0 || y < 0 || x + iw > w || y + ih > h) return false;
            foreach (var o in items) { if (o.uid == it.uid) continue; if (x < o.x + o.W && x + iw > o.x && y < o.y + o.H && y + ih > o.y) return false; }
            return true;
        }
        public Item At(int x, int y) { foreach (var o in items) if (x >= o.x && x < o.x + o.W && y >= o.y && y < o.y + o.H) return o; return null; }
        public bool FindSpot(Item it, out int sx, out int sy, out int sr)
        {
            int turns = it.BW == it.BH ? 1 : 2;
            for (int r = 0; r < turns; r++) for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) if (Fits(it, x, y, r)) { sx = x; sy = y; sr = r; return true; }
            sx = sy = sr = 0; return false;
        }
        public bool HasSpot(Item it) => FindSpot(it, out _, out _, out _);
        public void Place(Item it, int x, int y, int r = 0) { it.x = x; it.y = y; it.r = r; items.Add(it); }
        public Item Take(string uid) { for (int i = 0; i < items.Count; i++) if (items[i].uid == uid) { var o = items[i]; items.RemoveAt(i); return o; } return null; }

        /// <summary>Кладёт предмет, сначала докладывая в стопки. true, если влез целиком; остаток остаётся в it.n.</summary>
        public bool Add(Item it)
        {
            int st = it.d.stack, x, y, r;
            if (st > 1)
            {
                foreach (var o in items)
                {
                    if (o.id != it.id || o.n >= st) continue;
                    int k = Math.Min(st - o.n, it.n); o.n += k; it.n -= k;
                    if (it.n <= 0) return true;
                }
                while (it.n > st)
                {
                    var part = new Item(it.id, st);
                    if (!FindSpot(part, out x, out y, out r)) return false;
                    Place(part, x, y, r); it.n -= st;
                }
            }
            if (!FindSpot(it, out x, out y, out r)) return false;
            Place(it, x, y, r); return true;
        }
    }

    public static class Inv
    {
        /// <summary>Докладывает предмет в начатые стопки по всем сеткам. true, если предмет разошёлся целиком.</summary>
        public static bool TopUp(IList<Grid> grids, Item it)
        {
            int st = it.d.stack; if (st < 2) return false;
            foreach (var g in grids) foreach (var o in g.items)
                {
                    if (o == it || o.uid == it.uid || o.id != it.id || o.n >= st || o.hid) continue;
                    int k = Math.Min(st - o.n, it.n); o.n += k; it.n -= k; if (it.n <= 0) return true;
                }
            return false;
        }
        /// <summary>Кладёт n штук: сначала в начатые стопки всех сеток, потом на свободные клетки по порядку списка. Возвращает, сколько не влезло.</summary>
        public static int Give(IList<Grid> grids, string id, int n = 1)
        {
            int st = Data.items[id].stack;
            if (st > 1 && n > 0) { var top = new Item(id, n); if (TopUp(grids, top)) return 0; n = top.n; }
            while (n > 0)
            {
                var it = new Item(id, Math.Min(st, n)); int before = it.n; bool done = false;
                foreach (var g in grids) if (g.Add(it)) { done = true; break; }
                n -= done ? before : before - it.n;
                if (!done) return n;
            }
            return 0;
        }
        public static int Give(Grid g, string id, int n = 1) => Give(new[] { g }, id, n);
        public static int Count(IList<Grid> grids, Func<Item, bool> test) { int n = 0; foreach (var g in grids) foreach (var o in g.items) if (test(o)) n += o.n; return n; }
        public static int Consume(IList<Grid> grids, string id, int n)
        {
            foreach (var g in grids) for (int i = g.items.Count - 1; i >= 0 && n > 0; i--)
                {
                    var o = g.items[i]; if (o.id != id) continue;
                    int k = Math.Min(o.n, n); o.n -= k; n -= k;
                    if (o.n <= 0) g.items.RemoveAt(i);
                }
            return n;
        }
        public static double Weight(Item it)
        {
            double w = it.d.weight * it.n;
            if (it.mag > 0) w += it.mag * (it.magId != null ? Data.items[it.magId].weight : 0.01); if (it.mods != null) foreach (var m in it.mods) if (m != null) w += Data.items[m].weight;
            if (it.grid != null) foreach (var o in it.grid.items) w += Weight(o);
            return w;
        }
        public static double Value(Item it)
        {
            double v = it.d.price * it.n + (it.mag > 0 && it.magId != null ? it.mag * Data.items[it.magId].price : 0); if (it.mods != null) foreach (var m in it.mods) if (m != null) v += Data.items[m].price;
            if (it.grid != null) foreach (var o in it.grid.items) v += Value(o);
            return v;
        }
    }
}
