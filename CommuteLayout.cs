// 通勤布局分析 CommuteLayout —— 城市天际线1 只读分析 mod（2026-12-20）
// 用户要在游戏里直接看「哪里的布局让通勤变长」。不打补丁、不改存档，只读管理器数组：
//   按楼：每栋有员工的楼，员工住处到楼的平均直线距离、住得远的比例、附近公交站数、估算步行时间、建议
//   按区：每个上班区的员工主要从哪个区来、平均距离
//   总览：全城距离分布、估算步行时间、时间尺度说明
// 估算步行时间 = 直线距离 × 绕路系数 ÷ 每游戏小时步行米数；
// 每游戏小时步行米数 = 0.061 米/帧（cs1-mod-tech 运行时标定）× 当前成年人平均 m_walkSpeed × 2730.7 帧/游戏小时。
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml.Serialization;
using ColossalFramework;
using ColossalFramework.IO;
using ColossalFramework.UI;
using ICities;
using UnityEngine;

namespace CommuteLayout
{
    static class UIx
    {
        static void Split(string s, out string main, out string tip)
        {
            int i = s.IndexOf('（'); if (i < 0) i = s.IndexOf('(');
            if (i > 0) { main = s.Substring(0, i).TrimEnd(); tip = s.Substring(i).Trim('（', '）', '(', ')', ' '); } else { main = s; tip = ""; }
        }
        static void Wide(UILabel l) { if (l == null) return; l.wordWrap = false; l.autoSize = true; }
        public static object Slider(UIHelperBase g, string label, float min, float max, float step, float val, OnValueChanged cb)
        {
            string main, tip; Split(label, out main, out tip);
            string fmt = step < 0.1f ? "0.00" : step < 1f ? "0.0" : "0";
            UILabel lbl = null;
            var sl = g.AddSlider(main, min, max, step, val, v => { cb(v); if (lbl != null) lbl.text = main + "　【" + v.ToString(fmt) + "】"; }) as UISlider;
            if (sl != null)
            {
                sl.tooltip = tip.Length > 0 ? tip : main;
                lbl = sl.parent != null ? sl.parent.Find<UILabel>("Label") : null;
                if (lbl != null) { Wide(lbl); lbl.text = main + "　【" + val.ToString(fmt) + "】"; lbl.tooltip = sl.tooltip; }
            }
            return sl;
        }
    }

    public class Mod : LoadingExtensionBase, IUserMod
    {
        public string Name => "通勤布局分析 CommuteLayout 0.1.1";
        public string Description => "只读：在游戏里按楼、按区看员工住得多远、附近有没有公交站，并给布局建议。Ctrl+Shift+L 开关面板。";

        static Settings s => Settings.I;

        public void OnEnabled() { Settings.Load(); }
        public void OnDisabled() { Panel.Destroy(); }

        public override void OnLevelLoaded(LoadMode mode)
        {
            if (mode == LoadMode.LoadGame || mode == LoadMode.NewGame || mode == LoadMode.NewGameFromScenario || mode == LoadMode.LoadScenario) Panel.Create();
        }
        public override void OnLevelUnloading() { Panel.Destroy(); }

        public void OnSettingsUI(UIHelperBase helper)
        {
            var g = helper.AddGroup("分析参数（改完面板下次刷新就生效）");
            UIx.Slider(g, "住得远的门槛（公里；员工住处到单位直线距离超过它算远；默认 1.0）", 0.2f, 5f, 0.1f, s.FarKm, v => { s.FarKm = v; Settings.Save(); });
            UIx.Slider(g, "公交站搜索半径（米；楼周围这么远内的公交/地铁/火车等站点都算；默认 500）", 100f, 1500f, 50f, s.StopRadius, v => { s.StopRadius = v; Settings.Save(); });
            UIx.Slider(g, "绕路系数（直线距离 × 它 = 估算实际路程；2026-12-20 实测步行约 1.28；默认 1.3）", 1f, 2.5f, 0.05f, s.Detour, v => { s.Detour = v; Settings.Save(); });
            UIx.Slider(g, "员工少于几人不进排行（默认 3）", 1f, 20f, 1f, s.MinEmployees, v => { s.MinEmployees = v; Settings.Save(); });
            UIx.Slider(g, "面板自动刷新间隔（现实秒；默认 15）", 5f, 120f, 5f, s.RefreshSec, v => { s.RefreshSec = v; Settings.Save(); });
            var o = helper.AddGroup("其他");
            o.AddButton("面板位置和大小复位", () => { s.PanelX = 300f; s.PanelY = 100f; s.PanelW = 920f; s.PanelH = 560f; s.PanelCollapsed = false; Settings.Save(); Panel.ResetPos(); });
            o.AddButton("恢复默认设置", () => { Settings.I = new Settings(); Settings.Save(); Panel.ResetPos(); Debug.Log("[通勤布局] 已恢复默认设置，重开设置页可看到"); });
        }
    }

    public class Settings
    {
        public float FarKm = 1.0f, StopRadius = 500f, Detour = 1.3f, MinEmployees = 3f, RefreshSec = 15f;
        public float PanelX = 300f, PanelY = 100f, PanelW = 920f, PanelH = 560f;
        public bool PanelCollapsed = false;
        public static Settings I = new Settings();
        static string FilePath => Path.Combine(DataLocation.localApplicationData, "CommuteLayout.xml");
        public static void Load()
        {
            try { if (File.Exists(FilePath)) using (var r = new StreamReader(FilePath)) I = (Settings)new XmlSerializer(typeof(Settings)).Deserialize(r); }
            catch (Exception e) { Debug.LogWarning("[通勤布局] 读设置失败，用默认值: " + e.Message); I = new Settings(); }
        }
        public static void Save()
        {
            try { using (var w = new StreamWriter(FilePath)) new XmlSerializer(typeof(Settings)).Serialize(w, I); }
            catch (Exception e) { Debug.LogWarning("[通勤布局] 存设置失败: " + e.Message); }
        }
    }

    public class Threading : ThreadingExtensionBase
    {
        public override void OnUpdate(float realTimeDelta, float simulationTimeDelta)
        {
            bool mod = (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) && (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
            if (mod && Input.GetKeyDown(KeyCode.L)) Panel.Toggle();
        }
    }

    // ---------- 统计 ----------
    public class BRow { public ushort B; public string Name, Dist, Kind, Advice; public int N, Far, Stops; public float AvgKm, WalkH; public string TopHome; }
    public class DRow { public string Work, TopHome, Advice; public int N, Far, TopN; public float AvgKm, WalkH; }
    public class Overview { public int Workers, NoHome, Far; public float AvgKm, MedianKm, WalkMPerHour, AvgWalkH; public int[] Buckets = new int[5]; public int Stops; }

    public static class Analysis
    {
        public static readonly List<BRow> Buildings = new List<BRow>();
        public static readonly List<DRow> Districts = new List<DRow>();
        public static Overview Ov = new Overview();
        public static readonly string[] BucketName = { "<0.5km", "0.5–1km", "1–2km", "2–4km", "≥4km" };

        static string Dn(byte d) { if (d == 0) return "（未划区）"; try { var n = Singleton<DistrictManager>.instance.GetDistrictName(d); return string.IsNullOrEmpty(n) ? "区 " + d : n; } catch { return "区 " + d; } }

        static string Kind(BuildingInfo info)
        {
            if (info == null || info.m_class == null) return "?";
            switch (info.m_class.m_service)
            {
                case ItemClass.Service.Industrial: return "工业";
                case ItemClass.Service.Commercial: return "商业";
                case ItemClass.Service.Office: return "办公";
                case ItemClass.Service.PlayerIndustry: return "产业区";
                case ItemClass.Service.Education: case ItemClass.Service.PlayerEducation: return "教育";
                case ItemClass.Service.HealthCare: return "医疗";
                case ItemClass.Service.PublicTransport: return "交通";
                default: return "公共服务";
            }
        }

        // 每游戏小时步行米数：用当前已加载行人的成年人平均步速（装了真实步速 mod 会读到改后的值）
        public static float WalkMetersPerHour()
        {
            float sum = 0; int n = 0;
            try
            {
                uint cnt = (uint)PrefabCollection<CitizenInfo>.LoadedCount();
                for (uint i = 0; i < cnt; i++)
                {
                    var c = PrefabCollection<CitizenInfo>.GetLoaded(i);
                    if (c == null || c.m_walkSpeed <= 0f) continue;
                    var ph = c.m_agePhase;
                    if (ph == Citizen.AgePhase.Adult0 || ph == Citizen.AgePhase.Adult1 || ph == Citizen.AgePhase.Adult2 || ph == Citizen.AgePhase.Adult3) { sum += c.m_walkSpeed; n++; }
                }
            }
            catch (Exception e) { Debug.LogWarning("[通勤布局] 读步速失败: " + e.Message); }
            float speed = n > 0 ? sum / n : 1f;
            return 0.061f * speed * (65536f / 24f);
        }

        static List<Vector3> StopPositions()
        {
            var list = new List<Vector3>();
            var tm = Singleton<TransportManager>.instance; var lines = tm.m_lines.m_buffer; var nodes = Singleton<NetManager>.instance.m_nodes.m_buffer;
            for (int l = 1; l < tm.m_lines.m_size; l++)
            {
                if ((lines[l].m_flags & TransportLine.Flags.Created) == 0 || lines[l].m_stops == 0) continue;
                var info = lines[l].Info;
                if (info != null && (info.m_transportType == TransportInfo.TransportType.Taxi || info.m_transportType == TransportInfo.TransportType.Post || info.m_transportType == TransportInfo.TransportType.Fishing)) continue;
                ushort st = lines[l].m_stops; int guard = 0;
                do { list.Add(nodes[st].m_position); st = TransportLine.GetNextStop(st); } while (st != 0 && st != lines[l].m_stops && guard++ < 1024);
            }
            return list;
        }

        public static void Run()
        {
            var s = Settings.I;
            var cm = Singleton<CitizenManager>.instance; var cits = cm.m_citizens.m_buffer;
            var bm = Singleton<BuildingManager>.instance; var bs = bm.m_buildings.m_buffer; var dm = Singleton<DistrictManager>.instance;
            float walkM = WalkMetersPerHour();
            var stops = StopPositions();
            var byB = new Dictionary<ushort, List<uint>>();
            var kms = new List<float>();
            var ov = new Overview { WalkMPerHour = walkM, Stops = stops.Count };
            const Citizen.Flags skip = Citizen.Flags.Dead | Citizen.Flags.Tourist | Citizen.Flags.DummyTraffic | Citizen.Flags.MovingIn;
            for (uint c = 1; c < cits.Length; c++)
            {
                var f = cits[c].m_flags;
                if ((f & Citizen.Flags.Created) == 0 || (f & skip) != 0) continue;
                ushort wb = cits[c].m_workBuilding; if (wb == 0 || (bs[wb].m_flags & Building.Flags.Created) == 0) continue;
                // 学生的 m_workBuilding 是学校，跳过（只看上班的人）
                if ((f & Citizen.Flags.Student) != 0) continue;
                ov.Workers++;
                ushort hb = cits[c].m_homeBuilding; if (hb == 0) { ov.NoHome++; continue; }
                List<uint> l; if (!byB.TryGetValue(wb, out l)) byB[wb] = l = new List<uint>();
                l.Add(c);
            }
            Buildings.Clear();
            var dAgg = new Dictionary<byte, Dictionary<byte, int>>(); var dKm = new Dictionary<byte, float>(); var dN = new Dictionary<byte, int>(); var dFar = new Dictionary<byte, int>();
            float far = s.FarKm, r2 = s.StopRadius * s.StopRadius;
            foreach (var kv in byB)
            {
                ushort b = kv.Key; Vector3 wp = bs[b].m_position; byte wd = dm.GetDistrict(wp);
                float sum = 0; int nf = 0; var homeD = new Dictionary<byte, int>();
                foreach (var c in kv.Value)
                {
                    ushort hb = cits[c].m_homeBuilding; Vector3 hp = bs[hb].m_position;
                    float km = (hp - wp).magnitude / 1000f; sum += km; kms.Add(km); if (km > far) nf++;
                    ov.Buckets[km < 0.5f ? 0 : km < 1f ? 1 : km < 2f ? 2 : km < 4f ? 3 : 4]++;
                    byte hd = dm.GetDistrict(hp); int x; homeD.TryGetValue(hd, out x); homeD[hd] = x + 1;
                    Dictionary<byte, int> m; if (!dAgg.TryGetValue(wd, out m)) dAgg[wd] = m = new Dictionary<byte, int>();
                    m.TryGetValue(hd, out x); m[hd] = x + 1;
                }
                int n = kv.Value.Count;
                { float t; dKm.TryGetValue(wd, out t); dKm[wd] = t + sum; int u; dN.TryGetValue(wd, out u); dN[wd] = u + n; dFar.TryGetValue(wd, out u); dFar[wd] = u + nf; }
                if (n < (int)s.MinEmployees) continue;
                int stopsNear = 0; foreach (var p in stops) if ((p - wp).sqrMagnitude <= r2) stopsNear++;
                byte topD = 0; int topN = -1; foreach (var h in homeD) if (h.Value > topN) { topN = h.Value; topD = h.Key; }
                float avg = sum / n;
                var row = new BRow
                {
                    B = b, Name = bm.GetBuildingName(b, InstanceID.Empty) ?? "建筑 " + b, Dist = Dn(wd), Kind = Kind(bs[b].Info), N = n, Far = nf, Stops = stopsNear,
                    AvgKm = avg, WalkH = avg * 1000f * s.Detour / Mathf.Max(1f, walkM), TopHome = Dn(topD) + " " + (topN * 100 / n) + "%"
                };
                row.Advice = Advise(row);
                Buildings.Add(row);
            }
            Districts.Clear();
            foreach (var kv in dAgg)
            {
                byte topD = 0; int topN = -1; foreach (var h in kv.Value) if (h.Value > topN) { topN = h.Value; topD = h.Key; }
                int n = dN[kv.Key]; float avg = dKm[kv.Key] / Mathf.Max(1, n);
                var d = new DRow { Work = Dn(kv.Key), N = n, Far = dFar[kv.Key], AvgKm = avg, WalkH = avg * 1000f * s.Detour / Mathf.Max(1f, walkM), TopHome = Dn(topD), TopN = topN };
                bool self = topD == kv.Key;
                d.Advice = d.Far * 2 > d.N ? (self ? "区内也住得远：区太大或住宅在边上，插一块住宅/混合用地" : "员工多住在「" + d.TopHome + "」：两区之间修直达公交/地铁，或在本区补住宅")
                         : self ? "大多就近上班，布局不错" : "主要来自「" + d.TopHome + "」，距离还行";
                Districts.Add(d);
            }
            kms.Sort();
            ov.Far = 0; foreach (var k in kms) if (k > far) ov.Far++;
            ov.AvgKm = kms.Count > 0 ? Sum(kms) / kms.Count : 0f;
            ov.MedianKm = kms.Count > 0 ? kms[kms.Count / 2] : 0f;
            ov.AvgWalkH = ov.AvgKm * 1000f * s.Detour / Mathf.Max(1f, walkM);
            Ov = ov;
        }

        static float Sum(List<float> l) { float t = 0; foreach (var v in l) t += v; return t; }

        static string Advise(BRow r)
        {
            var s = Settings.I;
            bool farMost = r.Far * 2 > r.N;
            if (!farMost) return r.AvgKm < 0.5f ? "员工就住附近，布局好" : "距离还行";
            if (r.Stops == 0) return $"一半以上员工住在 {s.FarKm:0.0}km 外，{s.StopRadius:0} 米内没有公交站：楼旁加站，或在附近补住宅区";
            return $"一半以上员工住在 {s.FarKm:0.0}km 外（主要来自 {r.TopHome}）：附近补住宅区，或从那边修直达线";
        }

        public static string Export()
        {
            var dir = Path.Combine(DataLocation.localApplicationData, "CommuteLayout"); Directory.CreateDirectory(dir);
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            Func<string, string> Q = v => "\"" + (v ?? "").Replace("\"", "\"\"") + "\"";
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new StringBuilder("建筑ID,楼名,所在区,类型,员工数,住得远人数,平均直线距离km,估算步行游戏小时,附近公交站数,员工主要来自,建议\r\n");
            foreach (var r in Buildings)
                sb.Append(r.B).Append(',').Append(Q(r.Name)).Append(',').Append(Q(r.Dist)).Append(',').Append(Q(r.Kind)).Append(',').Append(r.N).Append(',').Append(r.Far).Append(',')
                  .Append(r.AvgKm.ToString("0.00", ci)).Append(',').Append(r.WalkH.ToString("0.0", ci)).Append(',').Append(r.Stops).Append(',').Append(Q(r.TopHome)).Append(',').Append(Q(r.Advice)).Append("\r\n");
            string p1 = Path.Combine(dir, "buildings_" + stamp + ".csv");
            File.WriteAllText(p1, sb.ToString(), new UTF8Encoding(true));
            sb = new StringBuilder("上班区,员工数,住得远人数,平均直线距离km,估算步行游戏小时,最多来自,来自该区人数,建议\r\n");
            foreach (var d in Districts)
                sb.Append(Q(d.Work)).Append(',').Append(d.N).Append(',').Append(d.Far).Append(',').Append(d.AvgKm.ToString("0.00", ci)).Append(',').Append(d.WalkH.ToString("0.0", ci)).Append(',')
                  .Append(Q(d.TopHome)).Append(',').Append(d.TopN).Append(',').Append(Q(d.Advice)).Append("\r\n");
            File.WriteAllText(Path.Combine(dir, "districts_" + stamp + ".csv"), sb.ToString(), new UTF8Encoding(true));
            Debug.Log("[通勤布局] 已导出：" + p1);
            return dir;
        }
    }

    // ---------- 面板 ----------
    public class Sizer
    {
        bool on; Vector3 start; Vector2 startSize; readonly UIPanel p; readonly Vector2 min;
        public Sizer(UIPanel panel, UIButton handle, Vector2 minSize)
        {
            p = panel; min = minSize;
            handle.eventMouseDown += (c, e) => { on = true; start = Input.mousePosition; startSize = p.size; };
        }
        public bool Update(out bool done)
        {
            done = false; if (!on) return false;
            if (!Input.GetMouseButton(0)) { on = false; done = true; return false; }
            var v = p.GetUIView(); float ratio = v != null ? v.fixedHeight / (float)Screen.height : 1f;
            Vector3 d = Input.mousePosition - start;
            var ns = new Vector2(Mathf.Max(min.x, startSize.x + d.x * ratio), Mathf.Max(min.y, startSize.y - d.y * ratio));
            if (ns == p.size) return false;
            p.size = ns; return true;
        }
        public static UIButton Handle(UIPanel p)
        {
            var b = p.AddUIComponent<UIButton>(); b.width = 18; b.height = 18; b.text = "◢"; b.textScale = 0.8f; b.tooltip = "拖动改变面板大小";
            b.normalBgSprite = "ButtonMenu"; b.hoveredBgSprite = "ButtonMenuHovered"; return b;
        }
    }

    public class Panel : UIPanel
    {
        static Panel inst;
        const float W = 920f, ColH = 40f, RowH = 22f, Top = 118f;
        const int MaxRows = 40, Cells = 8;
        static readonly string[] TabName = { "按楼排行", "按区去向", "总览" };
        static readonly string[][] Cols =
        {
            new[] { "楼名", "所在区", "类型", "员工", "住得远", "平均距离", "估算步行", "附近站" },
            new[] { "上班区", "员工", "住得远", "平均距离", "估算步行", "最多来自", "来自人数", "建议" },
            new[] { "项目", "数值", "", "", "", "", "", "" },
        };
        static readonly float[][] BaseX =
        {
            new float[] { 8, 220, 340, 410, 470, 540, 630, 720 },
            new float[] { 8, 160, 220, 290, 380, 470, 600, 680 },
            new float[] { 8, 240, 900, 900, 900, 900, 900, 900 },
        };
        readonly float[] colX = new float[Cells];
        readonly List<UIButton> rowBtn = new List<UIButton>(); readonly List<UILabel[]> rowCells = new List<UILabel[]>();
        readonly List<UIButton> headBtn = new List<UIButton>(); readonly List<UIButton> tabBtn = new List<UIButton>();
        UILabel title, status, legend; UIButton collapseBtn, closeBtn, sizer; UIDragHandle drag; Sizer resize; RoundBubble roundBtn;
        int tab, sortCol = 5, page, rows = 18; bool desc = true; float nextRefresh;
        readonly List<string[]> lines = new List<string[]>(); readonly List<ushort> lineB = new List<ushort>(); readonly List<string> lineTip = new List<string>();

        public static void Create() { if (inst == null) inst = (Panel)UIView.GetAView().AddUIComponent(typeof(Panel)); }
        public static void Destroy() { if (inst != null) { if (inst.roundBtn != null) UnityEngine.Object.Destroy(inst.roundBtn.gameObject); UnityEngine.Object.Destroy(inst.gameObject); inst = null; } }
        public static void Toggle()
        {
            if (inst == null) return;
            if (Settings.I.PanelCollapsed && inst.roundBtn != null) { if (inst.roundBtn.isVisible) inst.roundBtn.isVisible = false; else inst.roundBtn.Apply(inst, true); return; }
            inst.isVisible = !inst.isVisible; if (inst.isVisible) inst.Refresh();
        }
        public static void ResetPos()
        {
            if (inst == null) return;
            inst.relativePosition = new Vector3(Settings.I.PanelX, Settings.I.PanelY);
            inst.size = new Vector2(Mathf.Max(700, Settings.I.PanelW), Mathf.Max(300, Settings.I.PanelH));
            if (inst.roundBtn != null) inst.roundBtn.ResetPos();
            inst.Layout(); inst.ApplyCollapse();
        }

        public override void Start()
        {
            base.Start();
            backgroundSprite = "MenuPanel2"; width = W; height = Settings.I.PanelH; isVisible = false;
            relativePosition = new Vector3(Settings.I.PanelX, Settings.I.PanelY);
            drag = AddUIComponent<UIDragHandle>(); drag.relativePosition = Vector3.zero; drag.target = this; drag.width = W; drag.height = height;
            drag.eventMouseUp += (c, p) => { Settings.I.PanelX = relativePosition.x; Settings.I.PanelY = relativePosition.y; Settings.Save(); };
            title = AddUIComponent<UILabel>(); title.isInteractive = false; title.text = "通勤布局分析（Ctrl+Shift+L 开关，按住空白处拖动）"; title.relativePosition = new Vector3(10, 10);
            collapseBtn = Btn("－", W - 36, 6, 28, () => { Settings.I.PanelCollapsed = !Settings.I.PanelCollapsed; Settings.Save(); ApplyCollapse(); });
            closeBtn = Btn("×", W - 68, 6, 28, () => isVisible = false);
            for (int t = 0; t < TabName.Length; t++) { int k = t; tabBtn.Add(Btn(TabName[t], 10 + t * 96, 38, 90, () => { tab = k; page = 0; sortCol = k == 0 ? 5 : k == 1 ? 3 : 0; desc = k != 2; Apply(); })); }
            Btn("上一页", 310, 38, 64, () => { if (page > 0) page--; Apply(); });
            Btn("下一页", 378, 38, 64, () => { if ((page + 1) * rows < lines.Count) page++; Apply(); });
            Btn("刷新", 446, 38, 54, Refresh);
            Btn("导出 CSV", 504, 38, 84, () => { try { status.text = "已导出到 " + Analysis.Export(); } catch (Exception e) { status.text = "导出失败：" + e.Message; } });
            status = AddUIComponent<UILabel>(); status.isInteractive = false; status.textScale = 0.7f; status.relativePosition = new Vector3(10, 68);
            legend = AddUIComponent<UILabel>(); legend.isInteractive = false; legend.textScale = 0.62f; legend.autoSize = false; legend.wordWrap = true; legend.height = 16;
            legend.text = "图例：距离=员工住处到单位的直线距离｜估算步行=按当前步速和绕路系数算的游戏小时（常速 1 游戏小时≈45 现实秒）｜橙色行=一半以上员工住得远｜点一行跳到那栋楼";
            for (int c = 0; c < Cells; c++)
            {
                int k = c; var hb = Btn("", 0, 92, 60, () => { if (sortCol == k) desc = !desc; else { sortCol = k; desc = true; } Apply(); });
                hb.textScale = 0.7f; headBtn.Add(hb);
            }
            for (int i = 0; i < MaxRows; i++)
            {
                var rb = AddUIComponent<UIButton>(); rb.height = RowH - 1; rb.relativePosition = new Vector3(8, Top + i * RowH);
                rb.normalBgSprite = i % 2 == 0 ? "ButtonMenu" : ""; rb.hoveredBgSprite = "ButtonMenuHovered"; rb.opacity = 0.9f;
                int idx = i; rb.eventClick += (c, p) => Jump(idx);
                rowBtn.Add(rb);
                var cells = new UILabel[Cells];
                for (int c = 0; c < Cells; c++) { var l = AddUIComponent<UILabel>(); l.isInteractive = false; l.textScale = 0.65f; l.autoSize = false; l.height = 18; l.wordWrap = false; cells[c] = l; }
                rowCells.Add(cells);
            }
            sizer = Sizer.Handle(this); resize = new Sizer(this, sizer, new Vector2(700, 300));
            size = new Vector2(Mathf.Max(700, Settings.I.PanelW), Mathf.Max(300, Settings.I.PanelH));
            roundBtn = RoundBubble.Create("CommuteLayout", "通", "通勤布局分析（Ctrl+Shift+L）", () => { Settings.I.PanelCollapsed = false; Settings.Save(); ApplyCollapse(); });
            Layout(); ApplyCollapse();
        }

        void Layout()
        {
            float sx = width / W; var bx = BaseX[tab];
            for (int c = 0; c < Cells; c++) colX[c] = bx[c] * sx;
            for (int c = 0; c < Cells; c++)
            {
                float w = (c + 1 < Cells ? colX[c + 1] : width - 8) - colX[c] - 4;
                headBtn[c].relativePosition = new Vector3(colX[c], 92); headBtn[c].width = Mathf.Max(1, w);
            }
            for (int i = 0; i < rowBtn.Count; i++)
            {
                rowBtn[i].width = width - 16;
                for (int c = 0; c < Cells; c++)
                {
                    var l = rowCells[i][c]; l.relativePosition = new Vector3(colX[c] + 4, Top + 4 + i * RowH);
                    l.width = Mathf.Max(1, (c + 1 < Cells ? colX[c + 1] : width - 8) - colX[c] - 8);
                }
            }
            rows = Mathf.Clamp((int)((height - Top - 30) / RowH), 3, MaxRows);
            drag.width = width; drag.height = height;
            collapseBtn.relativePosition = new Vector3(width - 36, 6); closeBtn.relativePosition = new Vector3(width - 68, 6);
            legend.width = width - 20; legend.relativePosition = new Vector3(10, height - 24);
            sizer.relativePosition = new Vector3(width - 20, height - 20);
        }

        UIButton Btn(string t, float x, float y, float w, Action a)
        {
            var b = AddUIComponent<UIButton>(); b.text = t; b.textScale = 0.75f; b.width = w; b.height = 24; b.relativePosition = new Vector3(x, y);
            b.normalBgSprite = "ButtonMenu"; b.hoveredBgSprite = "ButtonMenuHovered"; b.pressedBgSprite = "ButtonMenuPressed";
            b.eventClick += (c, p) => a(); return b;
        }

        void ApplyCollapse()
        {
            bool col = Settings.I.PanelCollapsed;
            foreach (UIComponent c in components) if (c != drag && c != title && c != collapseBtn && c != closeBtn && c != sizer) c.isVisible = !col;
            height = col ? ColH : Mathf.Max(300, Settings.I.PanelH); drag.height = height; collapseBtn.text = col ? "＋" : "－";
            if (sizer != null) { sizer.isVisible = !col; sizer.relativePosition = new Vector3(width - 20, height - 20); }
            var o = Analysis.Ov;
            title.text = col ? $"通勤布局：上班 {o.Workers} 人，平均 {o.AvgKm:0.00}km，住得远 {(o.Workers > 0 ? o.Far * 100 / Mathf.Max(1, o.Workers) : 0)}%（Ctrl+Shift+L）"
                             : "通勤布局分析（Ctrl+Shift+L 开关，按住空白处拖动）";
            if (!col) { Layout(); Apply(); }
            if (roundBtn != null) { roundBtn.SetSummary(title.text); bool shown = isVisible || roundBtn.isVisible; roundBtn.isVisible = false; if (shown) roundBtn.Apply(this, col); }   // 折叠 = 只剩小圆圈
        }

        void Refresh()
        {
            try { Analysis.Run(); }
            catch (Exception e) { if (status != null) status.text = "统计失败：" + e.Message; Debug.LogWarning("[通勤布局] 统计失败: " + e); }
            nextRefresh = Time.realtimeSinceStartup + Settings.I.RefreshSec;
            if (Settings.I.PanelCollapsed) ApplyCollapse(); else Apply();
        }

        static string Km(float v) { return v.ToString("0.00") + "km"; }
        static string H(float v) { return v.ToString("0.0") + " 小时"; }

        void Build()
        {
            lines.Clear(); lineB.Clear(); lineTip.Clear();
            if (tab == 0)
            {
                var l = new List<BRow>(Analysis.Buildings);
                Comparison<BRow> cmp;
                switch (sortCol)
                {
                    case 0: cmp = (a, b) => string.CompareOrdinal(a.Name, b.Name); break;
                    case 1: cmp = (a, b) => string.CompareOrdinal(a.Dist, b.Dist); break;
                    case 2: cmp = (a, b) => string.CompareOrdinal(a.Kind, b.Kind); break;
                    case 3: cmp = (a, b) => a.N.CompareTo(b.N); break;
                    case 4: cmp = (a, b) => ((float)a.Far / a.N).CompareTo((float)b.Far / b.N); break;
                    case 7: cmp = (a, b) => a.Stops.CompareTo(b.Stops); break;
                    default: cmp = (a, b) => a.AvgKm.CompareTo(b.AvgKm); break;
                }
                l.Sort(desc ? (a, b) => cmp(b, a) : cmp);
                foreach (var r in l)
                {
                    lines.Add(new[] { r.Name, r.Dist, r.Kind, r.N.ToString(), (r.Far * 100 / r.N) + "%", Km(r.AvgKm), H(r.WalkH), r.Stops.ToString(), r.Far * 2 > r.N ? "!" : "" });
                    lineB.Add(r.B); lineTip.Add($"{r.Name}（{r.Dist}，{r.Kind}）员工 {r.N} 人，{r.Far} 人住在 {Settings.I.FarKm:0.0}km 外，主要来自 {r.TopHome}。建议：{r.Advice}（点击跳过去）");
                }
            }
            else if (tab == 1)
            {
                var l = new List<DRow>(Analysis.Districts);
                Comparison<DRow> cmp;
                switch (sortCol)
                {
                    case 0: cmp = (a, b) => string.CompareOrdinal(a.Work, b.Work); break;
                    case 1: cmp = (a, b) => a.N.CompareTo(b.N); break;
                    case 2: cmp = (a, b) => ((float)a.Far / Mathf.Max(1, a.N)).CompareTo((float)b.Far / Mathf.Max(1, b.N)); break;
                    case 5: cmp = (a, b) => string.CompareOrdinal(a.TopHome, b.TopHome); break;
                    case 6: cmp = (a, b) => a.TopN.CompareTo(b.TopN); break;
                    default: cmp = (a, b) => a.AvgKm.CompareTo(b.AvgKm); break;
                }
                l.Sort(desc ? (a, b) => cmp(b, a) : cmp);
                foreach (var d in l)
                {
                    lines.Add(new[] { d.Work, d.N.ToString(), (d.Far * 100 / Mathf.Max(1, d.N)) + "%", Km(d.AvgKm), H(d.WalkH), d.TopHome, d.TopN + "（" + (d.TopN * 100 / Mathf.Max(1, d.N)) + "%）", d.Advice, d.Far * 2 > d.N ? "!" : "" });
                    lineB.Add(0); lineTip.Add(d.Work + "：" + d.Advice);
                }
            }
            else
            {
                var o = Analysis.Ov; int tot = 0; foreach (var b in o.Buckets) tot += b;
                Action<string, string, string> add = (k, v, tip) => { lines.Add(new[] { k, v, "", "", "", "", "", "", "" }); lineB.Add(0); lineTip.Add(tip); };
                add("上班的人（不含学生、游客）", o.Workers.ToString(), "有工作单位的市民");
                add("其中没有住处的", o.NoHome.ToString(), "刚搬来或无家可归，不计入距离");
                add("平均直线距离 / 中位数", Km(o.AvgKm) + " / " + Km(o.MedianKm), "员工住处到单位的直线距离");
                add($"住得远（>{Settings.I.FarKm:0.0}km）", o.Far + "（" + (o.Far * 100 / Mathf.Max(1, tot)) + "%）", "门槛在设置页调");
                for (int i = 0; i < o.Buckets.Length; i++) add("　距离 " + Analysis.BucketName[i], o.Buckets[i] + "（" + (o.Buckets[i] * 100 / Mathf.Max(1, tot)) + "%）", "按直线距离分组的人数");
                add("当前步速：每游戏小时步行", o.WalkMPerHour.ToString("0") + " 米", "0.061 米/帧 × 成年人平均步速 × 2731 帧/游戏小时（装了真实步速会变慢）");
                add("平均距离估算步行", H(o.AvgWalkH) + "（约 " + (o.AvgWalkH * 45f / 60f).ToString("0.0") + " 现实分钟，常速）", "直线距离 × 绕路系数 ÷ 步行速度");
                add("全城公交站点数", o.Stops.ToString(), "公交、地铁、火车、电车、单轨等线路的站点（不含出租车、邮政）");
                add("提示", "游戏里通勤几小时是正常的时间尺度，不是 bug", "原版作息 8 点前后出门、16 点前后下班；单程太长的话，人刚到单位就该下班了，到岗率会低");
            }
        }

        void Apply()
        {
            if (rowBtn.Count == 0 || Settings.I.PanelCollapsed) return;
            Layout(); Build();
            for (int t = 0; t < tabBtn.Count; t++) tabBtn[t].textColor = t == tab ? new Color(1f, 0.85f, 0.3f) : Color.white;
            for (int c = 0; c < Cells; c++) headBtn[c].text = Cols[tab][c] + (c == sortCol && tab != 2 ? (desc ? " ▼" : " ▲") : "");
            int pages = Mathf.Max(1, (lines.Count + rows - 1) / rows); if (page >= pages) page = pages - 1;
            var o = Analysis.Ov;
            status.text = $"第 {page + 1}/{pages} 页，共 {lines.Count} 行｜上班 {o.Workers} 人，平均 {o.AvgKm:0.00}km，住得远 {(o.Far * 100 / Mathf.Max(1, o.Workers))}%｜步行 {o.WalkMPerHour:0} 米/游戏小时｜{DateTime.Now:HH:mm:ss} 刷新";
            for (int i = 0; i < MaxRows; i++)
            {
                int k = page * rows + i; bool show = i < rows && k < lines.Count;
                rowBtn[i].isVisible = show; foreach (var l in rowCells[i]) l.isVisible = show;
                if (!show) continue;
                var x = lines[k]; bool warn = x[8] == "!";
                for (int c = 0; c < Cells; c++) { rowCells[i][c].text = x[c]; rowCells[i][c].textColor = warn ? new Color(1f, 0.65f, 0.45f) : Color.white; }
                rowBtn[i].tooltip = lineTip[k];
            }
        }

        void Jump(int i)
        {
            int k = page * rows + i; if (k >= lineB.Count) return;
            ushort b = lineB[k]; if (b == 0) return;
            var bs = Singleton<BuildingManager>.instance.m_buildings.m_buffer;
            if ((bs[b].m_flags & Building.Flags.Created) == 0) { status.text = "这栋楼已经不在了，请刷新"; return; }   // 跳之前核对：楼可能已被拆、编号被复用
            var cam = ToolsModifierControl.cameraController; if (cam == null) return;
            var id = InstanceID.Empty; id.Building = b;
            cam.SetTarget(id, bs[b].m_position, true);
            Debug.Log("[通勤布局] 跳到建筑 " + b + "：" + lines[k][0]);
        }

        public override void Update()
        {
            base.Update();
            bool done;
            if (resize != null && resize.Update(out done)) { Layout(); Apply(); }
            if (resize != null) { resize.Update(out done); if (done) { Settings.I.PanelW = width; Settings.I.PanelH = height; Settings.Save(); } }
            if (isVisible && Time.realtimeSinceStartup > nextRefresh) Refresh();
        }
    }
}
