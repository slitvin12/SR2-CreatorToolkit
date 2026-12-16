using System;
using System.Collections.Generic;

namespace CreatorToolkit;

// 9-language UI strings (ru, en, fr, de, es, zh, ja, ko, pt) for the v1.2.0 / v0.10.0 deep FPS
// engine, adaptive FPS target, and live frame telemetry. Kept isolated from Loc.cs / Loc*.tsv.
// All translated non-RU strings contain no Cyrillic, so passing FpsLocCatalog.T(...) into L.Label /
// Button / Hint passes Loc.T as a zero-cost identity while honouring live game language switches.
internal static class FpsLocCatalog
{
    internal static readonly string[] SupportedLanguages = { "ru", "en", "fr", "de", "es", "zh", "ja", "ko", "pt" };

    private sealed class Entry
    {
        internal readonly string Ru, En, Fr, De, Es, Zh, Ja, Ko, Pt;
        internal Entry(string ru, string en, string fr, string de, string es, string zh, string ja, string ko, string pt)
        { Ru = ru; En = en; Fr = fr; De = de; Es = es; Zh = zh; Ja = ja; Ko = ko; Pt = pt; }
        internal string For(string lang) => lang switch
        {
            "ru" => Ru,
            "fr" => Fr,
            "de" => De,
            "es" => Es,
            "zh" => Zh,
            "ja" => Ja,
            "ko" => Ko,
            "pt" => Pt,
            _ => En
        };
    }

    private static readonly Dictionary<string, Entry> Entries = new(StringComparer.Ordinal)
    {
        // Subtabs (concise so 7 subtabs fit comfortably in both SlimeFPS and Creator Toolkit)
        ["tab.textures"] = new("Текстуры", "Textures", "Textures", "Texturen", "Texturas", "纹理", "テクスチャ", "텍스처", "Texturas"),
        ["tab.distance"] = new("Дальность", "Distance", "Distance", "Distanz", "Distancia", "视距", "描画距離", "거리", "Distância"),
        ["tab.effects"] = new("Эффекты", "Effects", "Effets", "Effekte", "Efectos", "后期特效", "エフェクト", "효과", "Efeitos"),
        ["tab.runtime"] = new("Runtime FPS", "Runtime FPS", "Runtime FPS", "Runtime FPS", "Runtime FPS", "运行时 FPS", "実行時 FPS", "런타임 FPS", "Runtime FPS"),
        ["tab.upscale"] = new("Апскейл", "Upscale", "Upscale", "Upscaling", "Escalado", "超分缩放", "アップスケール", "업스케일", "Upscale"),
        ["tab.scene"] = new("Сцена / HDRP", "Scene / HDRP", "Scène / HDRP", "Szene / HDRP", "Escena / HDRP", "场景 / HDRP", "シーン・HDRP", "씬 · HDRP", "Cena / HDRP"),
        ["tab.adaptive"] = new("Авто-FPS", "Auto-FPS", "Auto-FPS", "Auto-FPS", "Auto-FPS", "自适应 FPS", "自動 FPS", "자동 FPS", "Auto-FPS"),

        // Top bar / HUD toggles
        ["hud.telemetry.on"] = new("Телеметрия: ВКЛ", "Telemetry: ON", "Télémétrie : OUI", "Telemetrie: AN", "Telemetría: SÍ", "遥测 HUD：开", "テレメトリ：ON", "텔레메트리: 켜짐", "Telemetria: LIG"),
        ["hud.telemetry.off"] = new("Телеметрия: ВЫКЛ", "Telemetry: OFF", "Télémétrie : NON", "Telemetrie: AUS", "Telemetría: NO", "遥测 HUD：关", "テレメトリ：OFF", "텔레메트리: 꺼짐", "Telemetria: DES"),
        ["hud.extended.on"] = new("Расширенный HUD (1% Low / Tier): ВКЛ", "Extended HUD (1% Low / Tier): ON", "HUD étendu (1% Low / Palier) : OUI", "Erw. HUD (1% Low / Stufe): AN", "HUD ampliado (1% Low / Nivel): SÍ", "扩展 HUD（1% Low / 档位）：开", "拡張HUD (1% Low / Tier)：ON", "확장 HUD (1% Low / 티어): 켜짐", "HUD estendido (1% Low / Nível): LIG"),
        ["hud.extended.off"] = new("Расширенный HUD (1% Low / Tier): ВЫКЛ", "Extended HUD (1% Low / Tier): OFF", "HUD étendu (1% Low / Palier) : NON", "Erw. HUD (1% Low / Stufe): AUS", "HUD ampliado (1% Low / Nivel): NO", "扩展 HUD（1% Low / 档位）：关", "拡張HUD (1% Low / Tier)：OFF", "확장 HUD (1% Low / 티어): 꺼짐", "HUD estendido (1% Low / Nível): DES"),

        // Common states
        ["state.on"] = new("ВКЛ", "ON", "OUI", "AN", "SÍ", "开", "ON", "켜짐", "LIG"),
        ["state.off"] = new("ВЫКЛ", "OFF", "NON", "AUS", "NO", "关", "OFF", "꺼짐", "DES"),
        ["state.game"] = new("Игра", "Game", "Jeu", "Spiel", "Juego", "原版", "ゲーム", "기본", "Jogo"),
        ["state.balanced"] = new("Баланс", "Balanced", "Équilibré", "Ausgew.", "Equilib.", "均衡", "バランス", "균형", "Equilib."),
        ["state.med"] = new("Сред.", "Med", "Moy.", "Mittel", "Med", "中", "中", "중", "Méd."),
        ["state.high"] = new("Макс", "High", "Élevé", "Hoch", "Alto", "高", "高", "높음", "Alto"),
        ["unit.ms"] = new("мс", "ms", "ms", "ms", "ms", "毫秒", "ms", "ms", "ms"),
        ["unit.m"] = new("м", "m", "m", "m", "m", "米", "m", "m", "m"),

        // Scene & HDRP subpage cards
        ["card.actors.title"] = new("Ранчо и актёры", "Ranch & Actors", "Ranch & Acteurs", "Ranch & Akteure", "Rancho y actores", "牧场与实体", "牧場・アクター", "목장 · 액터", "Rancho e Atores"),
        ["actors.skin.on"] = new("Скининг и аниматор вдали: ВКЛ", "Distant Skin & Anim Cull: ON", "Skin & Anim distants : OUI", "Ferne Skin/Anim: AN", "Skin/Anim lejanos: SÍ", "远距蒙皮/动画裁剪：开", "遠距離スキン/アニメ削減：ON", "원거리 스키닝/애니 제한: 켜짐", "Skin/Anim distantes: LIG"),
        ["actors.skin.off"] = new("Скининг и аниматор вдали: ВЫКЛ", "Distant Skin & Anim Cull: OFF", "Skin & Anim distants : NON", "Ferne Skin/Anim: AUS", "Skin/Anim lejanos: NO", "远距蒙皮/动画裁剪：关", "遠距離スキン/アニメ削減：OFF", "원거리 스키닝/애니 제한: 꺼짐", "Skin/Anim distantes: DES"),
        ["actors.loose.on"] = new("Тени и сон плортов/предметов: ВКЛ", "Loose Plort Shadows & Sleep: ON", "Ombres & veille plorts : OUI", "Plort-Schatten & Schlaf: AN", "Sombras/sueño plorts: SÍ", "散落结晶阴影与休眠：开", "プロート影削減・スリープ：ON", "플로트 그림자·절전: 켜짐", "Sombras/sono plorts: LIG"),
        ["actors.loose.off"] = new("Тени и сон плортов/предметов: ВЫКЛ", "Loose Plort Shadows & Sleep: OFF", "Ombres & veille plorts : NON", "Plort-Schatten & Schlaf: AUS", "Sombras/sueño plorts: NO", "散落结晶阴影与休眠：关", "プロート影削減・スリープ：OFF", "플로트 그림자·절전: 꺼짐", "Sombras/sono plorts: DES"),
        ["actors.fx.on"] = new("Частицы слаймов вдали: ВКЛ", "Distant Actor Sparkles: ON", "Particules acteurs : OUI", "Ferne Akteur-Partikel: AN", "Partículas de actores: SÍ", "远距史莱姆粒子节流：开", "遠距離アクター粒子制限：ON", "원거리 액터 파티클 절감: 켜짐", "Partículas de atores: LIG"),
        ["actors.fx.off"] = new("Частицы слаймов вдали: ВЫКЛ", "Distant Actor Sparkles: OFF", "Particules acteurs : NON", "Ferne Akteur-Partikel: AUS", "Partículas de actores: NO", "远距史莱姆粒子节流：关", "遠距離アクター粒子制限：OFF", "원거리 액터 파티클 절감: 꺼짐", "Partículas de atores: DES"),
        ["actors.radius"] = new("Радиус:", "Radius:", "Rayon :", "Radius:", "Radio:", "半径：", "距離：", "반경:", "Raio:"),

        ["card.hdrp.title"] = new("HDRP свет и объёмный туман", "HDRP Lighting & Volumetric Fog", "Éclairage HDRP & Brouillard", "HDRP-Licht & Vol.-Nebel", "Luz HDRP y niebla vol.", "HDRP 光照与体积雾", "HDRP ライティング・霧", "HDRP 조명 · 볼류메트릭", "Luz HDRP e névoa vol."),
        ["hdrp.volfog.on"] = new("Объёмный туман: ВЫКЛ (быстрее)", "Volumetric Fog: OFF (faster)", "Brouillard vol. : NON (rapide)", "Vol.-Nebel: AUS (schneller)", "Niebla vol.: NO (más rápido)", "体积雾：关闭（提速）", "ボリューメトリック霧：OFF", "볼류메트릭 안개: 끔(빠름)", "Névoa vol.: DES (rápido)"),
        ["hdrp.volfog.off"] = new("Объёмный туман: Игра", "Volumetric Fog: Game", "Brouillard vol. : Jeu", "Vol.-Nebel: Spiel", "Niebla vol.: Juego", "体积雾：原版", "ボリューメトリック霧：ゲーム", "볼류메트릭 안개: 기본", "Névoa vol.: Jogo"),
        ["hdrp.lights.on"] = new("Тени дальних ламп: ВЫКЛ", "Distant Point Shadows: OFF", "Ombres lampes loin : NON", "Ferne Lichtschatten: AUS", "Sombras luces lejanas: NO", "远距点光源阴影：关闭", "遠距離ライト影：OFF", "원거리 광원 그림자: 끔", "Sombras luzes longe: DES"),
        ["hdrp.lights.off"] = new("Тени дальних ламп: Игра", "Distant Point Shadows: Game", "Ombres lampes loin : Jeu", "Ferne Lichtschatten: Spiel", "Sombras luces lejanas: Juego", "远距点光源阴影：原版", "遠距離ライト影：ゲーム", "원거리 광원 그림자: 기본", "Sombras luzes longe: Jogo"),
        ["hdrp.cascades"] = new("Каскады теней:", "Shadow Cascades:", "Cascades d'ombre :", "Schatten-Kaskaden:", "Cascadas sombra:", "阴影级联：", "影カスケード：", "그림자 캐스케이드:", "Cascatas sombra:"),

        ["card.cull.title"] = new("Отсечение слоёв и рельеф", "Layer Culling & Terrain", "Culling couches & Terrain", "Layer-Culling & Terrain", "Culling capas y terreno", "层级剔除与地形", "レイヤーカリング・地形", "레이어 컬링 · 지형", "Culling camadas e terreno"),
        ["cull.layer.on"] = new("Сферическое отсечение: ВКЛ", "Spherical Layer Cull: ON", "Culling sphérique : OUI", "Sphärisches Culling: AN", "Culling esférico: SÍ", "球形层级剔除：开", "球状レイヤーカリング：ON", "구형 레이어 컬링: 켜짐", "Culling esférico: LIG"),
        ["cull.layer.off"] = new("Сферическое отсечение: ВЫКЛ", "Spherical Layer Cull: OFF", "Culling sphérique : NON", "Sphärisches Culling: AUS", "Culling esférico: NO", "球形层级剔除：关", "球状レイヤーカリング：OFF", "구형 레이어 컬링: 꺼짐", "Culling esférico: DES"),
        ["cull.decor.on"] = new("Тени травы и декора: ВЫКЛ", "Grass & Decor Shadows: OFF", "Ombres herbe/décor : NON", "Gras/Deko-Schatten: AUS", "Sombras hierba/deco: NO", "草丛装饰阴影：关闭", "草・装飾の影：OFF", "풀·장식 그림자: 끔", "Sombras grama/deco: DES"),
        ["cull.decor.off"] = new("Тени травы и декора: Игра", "Grass & Decor Shadows: Game", "Ombres herbe/décor : Jeu", "Gras/Deko-Schatten: Spiel", "Sombras hierba/deco: Juego", "草丛装饰阴影：原版", "草・装飾の影：ゲーム", "풀·장식 그림자: 기본", "Sombras grama/deco: Jogo"),
        ["cull.terrain"] = new("Рельеф / деревья:", "Terrain / Trees:", "Terrain / Arbres :", "Terrain / Bäume:", "Terreno / Árboles:", "地形/树木：", "地形・木：", "지형 / 나무:", "Terreno / Árvores:"),

        ["card.quality.title"] = new("Качество и сглаживание", "Quality & Anti-Aliasing", "Qualité & Antialiasing", "Qualität & Kantenglätt.", "Calidad y AA", "画质与抗锯齿", "品質・アンチエイリアス", "품질 · 안티앨리어싱", "Qualidade e AA"),
        ["qual.skin"] = new("Кости скининга:", "Skin Weights:", "Os de skinning :", "Skin-Gewichte:", "Huesos skinning:", "骨骼权重：", "スキンウェイト：", "스킨 웨이트:", "Ossos skinning:"),
        ["qual.aa"] = new("Сглаживание AA:", "Anti-Aliasing:", "Antialiasing :", "Kantenglättung:", "Antialiasing:", "抗锯齿：", "AA 品質：", "안티앨리어싱:", "Antialiasing:"),
        ["qual.flags.on"] = new("Быстрые флаги (Aniso/Probes): ВКЛ", "Fast Quality Flags (Aniso/Probes): ON", "Drapeaux rapides (Aniso/Probes) : OUI", "Schnelle Flags (Aniso/Probes): AN", "Banderas rápidas (Aniso/Probes): SÍ", "快速质量开关（各向异性/探针）：开", "高速品質フラグ (異方性/プローブ)：ON", "고속 품질 플래그(이방성/프로브): 켜짐", "Flags rápidas (Aniso/Probes): LIG"),
        ["qual.flags.off"] = new("Быстрые флаги (Aniso/Probes): ВЫКЛ", "Fast Quality Flags (Aniso/Probes): OFF", "Drapeaux rapides (Aniso/Probes) : NON", "Schnelle Flags (Aniso/Probes): AUS", "Banderas rápidas (Aniso/Probes): NO", "快速质量开关（各向异性/探针）：关", "高速品質フラグ (異方性/プローブ)：OFF", "고속 품질 플래그(이방성/프로브): 꺼짐", "Flags rápidas (Aniso/Probes): DES"),

        // Auto-FPS & Telemetry subpage
        ["card.adaptive.title"] = new("Адаптивная цель FPS (авто-масштабирование)", "Adaptive FPS Target (Auto-Scaler)", "Cible FPS adaptative (Auto-Scaler)", "Adaptives FPS-Ziel (Auto-Scaler)", "Objetivo FPS adaptativo (Auto)", "自适应目标 FPS（自动缩放）", "動的 FPS ターゲット（自動調整）", "적응형 FPS 목표 (자동 스케일러)", "Meta de FPS adaptativa (Auto)"),
        ["adaptive.hint"] = new("Плавно повышает уровень разгрузки (T1–T4) при просадках и снижает обратно с гистерезисом без скачков.",
            "Smoothly steps up relief tiers (T1–T4) under load and steps back down with hysteresis — zero oscillation.",
            "Ajuste doucement les paliers (T1–T4) sous charge et redescend avec hystérésis, sans oscillation.",
            "Erhöht Stufen (T1–T4) sanft bei Last und regelt mit Hysterese zurück — ohne Flackern.",
            "Escala niveles (T1–T4) suavemente bajo carga y baja con histéresis, sin oscilaciones.",
            "高负载时平滑提升减负档位（T1–T4），恢复时带滞回回落，绝不频繁抖动。",
            "負荷時に軽減ティア(T1–T4)を滑らかに上げ、ヒステリシスで安定して戻します。",
            "부하 시 완화 티어(T1–T4)를 부드럽게 올리고 히스테리시스로 흔들림 없이 복구합니다.",
            "Eleva níveis (T1–T4) sob carga e reduz com histerese, sem oscilações."),
        ["adaptive.state.off"] = new("Авто-FPS выключен · работают только выбранные вручную параметры",
            "Auto-FPS off · only manually chosen settings are active",
            "Auto-FPS désactivé · seuls les réglages manuels sont actifs",
            "Auto-FPS aus · nur manuelle Einstellungen aktiv",
            "Auto-FPS desactivado · solo ajustes manuales activos",
            "自适应 FPS 已关闭 · 仅应用手动选择的项目",
            "自動 FPS オフ · 手動設定のみ有効",
            "자동 FPS 꺼짐 · 수동 설정만 적용됨",
            "Auto-FPS desligado · apenas ajustes manuais ativos"),
        ["adaptive.state.active"] = new("Цель: {0} FPS · активен тир T{1}/4 · {2}",
            "Target: {0} FPS · active tier T{1}/4 · {2}",
            "Cible : {0} FPS · palier T{1}/4 · {2}",
            "Ziel: {0} FPS · Stufe T{1}/4 · {2}",
            "Meta: {0} FPS · nivel T{1}/4 · {2}",
            "目标：{0} FPS · 当前档位 T{1}/4 · {2}",
            "目標：{0} FPS · 現在ティア T{1}/4 · {2}",
            "목표: {0} FPS · 활성 티어 T{1}/4 · {2}",
            "Meta: {0} FPS · nível T{1}/4 · {2}"),
        ["adaptive.phase.steady"] = new("стабильно", "steady", "stable", "stabil", "estable", "稳定", "安定", "안정", "estável"),
        ["adaptive.phase.rising"] = new("усиление разгрузки…", "stepping up relief…", "renforcement…", "verstärke…", "subiendo alivio…", "正在提升减负…", "軽減を強化中…", "완화 강화 중…", "elevando alívio…"),
        ["adaptive.phase.easing"] = new("смягчение обратно…", "easing relief…", "allègement…", "lockere…", "reduciendo alivio…", "正在平滑回落…", "軽減を緩和中…", "완화 해제 중…", "reduzindo alívio…"),
        ["adaptive.phase.paused"] = new("пауза (меню/загрузка)", "paused (menu/load)", "en pause (menu/charg.)", "pausiert (Menü/Laden)", "en pausa (menú/carga)", "暂停（菜单/加载）", "一時停止（メニュー/読込）", "일시정지(메뉴/로딩)", "pausado (menu/carga)"),

        ["card.telemetry.title"] = new("Телеметрия кадров (реальное время)", "Live Frame Telemetry", "Télémétrie d'images en direct", "Live-Frame-Telemetrie", "Telemetría de cuadros", "实时帧率遥测", "リアルタイムフレーム計測", "실시간 프레임 텔레메트리", "Telemetria de quadros"),
        ["telemetry.avg"] = new("Средний FPS: {0}  ({1} мс)", "Avg FPS: {0}  ({1} ms)", "FPS moy. : {0}  ({1} ms)", "Ø FPS: {0}  ({1} ms)", "FPS prom.: {0}  ({1} ms)", "平均 FPS：{0}  （{1} 毫秒）", "平均 FPS：{0}  ({1} ms)", "평균 FPS: {0}  ({1} ms)", "FPS méd.: {0}  ({1} ms)"),
        ["telemetry.low"] = new("1% Low FPS: {0}  (P99 {1} мс)", "1% Low FPS: {0}  (P99 {1} ms)", "1% Low FPS : {0}  (P99 {1} ms)", "1% Low FPS: {0}  (P99 {1} ms)", "1% Low FPS: {0}  (P99 {1} ms)", "1% Low FPS：{0}  （P99 {1} 毫秒）", "1% Low FPS：{0}  (P99 {1} ms)", "1% Low FPS: {0}  (P99 {1} ms)", "1% Low FPS: {0}  (P99 {1} ms)"),
        ["telemetry.peak"] = new("Макс. кадр: {0} мс · выборок: {1}", "Worst frame: {0} ms · samples: {1}", "Pire image : {0} ms · éch. : {1}", "Max. Frame: {0} ms · Proben: {1}", "Peor cuadro: {0} ms · muestras: {1}", "最慢帧：{0} 毫秒 · 样本数：{1}", "最大フレーム：{0} ms · サンプル：{1}", "최대 프레임: {0} ms · 샘플: {1}", "Pior quadro: {0} ms · amostras: {1}"),
        ["telemetry.waiting"] = new("Сбор данных кадров…", "Collecting frame samples…", "Collecte des images…", "Sammle Frame-Daten…", "Recopilando cuadros…", "正在采集帧数据…", "フレーム計測中…", "프레임 데이터 수집 중…", "Coletando quadros…"),

        ["card.relief.title"] = new("Активная разгрузка движка", "Active Engine Relief", "Allègement moteur actif", "Aktive Engine-Entlastung", "Alivio activo del motor", "当前引擎减负统计", "アクティブなエンジン軽減", "활성 엔진 부하 완화", "Alívio ativo do motor"),
        ["relief.actors"] = new("Актёры: {0} · аниматоры: {1} · скины: {2}", "Actors: {0} · animators: {1} · skins: {2}", "Acteurs : {0} · anim. : {1} · skins : {2}", "Akteure: {0} · Anim.: {1} · Skins: {2}", "Actores: {0} · anim.: {1} · skins: {2}", "实体：{0} · 动画裁剪：{1} · 蒙皮：{2}", "アクター：{0} · アニメ：{1} · スキン：{2}", "액터: {0} · 애니메이터: {1} · 스킨: {2}", "Atores: {0} · anim.: {1} · skins: {2}"),
        ["relief.loose"] = new("Плорты/предметы: тени {0} · сон {1} · частицы {2}", "Loose items: shadows {0} · sleep {1} · FX {2}", "Objets : ombres {0} · veille {1} · FX {2}", "Objekte: Schatten {0} · Schlaf {1} · FX {2}", "Objetos: sombras {0} · sueño {1} · FX {2}", "散落物：去阴影 {0} · 休眠 {1} · 粒子 {2}", "アイテム：影削減 {0} · スリープ {1} · 粒子 {2}", "아이템: 그림자 {0} · 절전 {1} · FX {2}", "Itens: sombras {0} · sono {1} · FX {2}"),
        ["relief.hdrp"] = new("HDRP: туман {0} · каскады {1} · лампы {2} · трава {3}", "HDRP: fog {0} · cascades {1} · lights {2} · grass {3}", "HDRP : brouil. {0} · casc. {1} · lampes {2} · herbe {3}", "HDRP: Nebel {0} · Kask. {1} · Licht {2} · Gras {3}", "HDRP: niebla {0} · casc. {1} · luces {2} · hierba {3}", "HDRP：雾 {0} · 级联 {1} · 灯光 {2} · 草影 {3}", "HDRP：霧 {0} · カスケード {1} · 光 {2} · 草影 {3}", "HDRP: 안개 {0} · 캐스케이드 {1} · 광원 {2} · 풀 {3}", "HDRP: névoa {0} · casc. {1} · luzes {2} · grama {3}"),
        ["relief.layers"] = new("Отсечение слоёв: {0} · рельеф: {1} · конфликты: {2}", "Layer cull: {0} · terrains: {1} · conflicts: {2}", "Culling couches : {0} · terrains : {1} · conflits : {2}", "Layer-Cull: {0} · Terrains: {1} · Konflikte: {2}", "Culling capas: {0} · terrenos: {1} · conflictos: {2}", "层级剔除：{0} · 地形：{1} · 冲突：{2}", "レイヤー削減：{0} · 地形：{1} · 競合：{2}", "레이어 컬링: {0} · 지형: {1} · 충돌: {2}", "Culling camadas: {0} · terrenos: {1} · conflitos: {2}"),
        ["relief.idle"] = new("Глубокий движок выключен — все параметры игры в оригинале.",
            "Deep engine is idle — all game settings are vanilla.",
            "Moteur profond inactif — réglages d'origine du jeu.",
            "Deep-Engine inaktiv — alle Spieleinstellungen original.",
            "Motor profundo inactivo — ajustes originales del juego.",
            "深度引擎未启用——所有游戏设置保持原版。",
            "ディープエンジン停止中 — ゲーム設定は標準です。",
            "딥 엔진 대기 중 — 모든 게임 설정이 기본값입니다.",
            "Motor profundo inativo — ajustes originais do jogo."),

        // Compact header & status
        ["status.deep.active"] = new("Движок FPS: тир T{0} · актёры {1} · тени {2} · лампы {3}",
            "FPS Engine: Tier T{0} · actors {1} · shadows {2} · lights {3}",
            "Moteur FPS : Palier T{0} · acteurs {1} · ombres {2} · lampes {3}",
            "FPS-Engine: Stufe T{0} · Akteure {1} · Schatten {2} · Licht {3}",
            "Motor FPS: Nivel T{0} · actores {1} · sombras {2} · luces {3}",
            "FPS 引擎：T{0} 档 · 实体 {1} · 阴影 {2} · 灯光 {3}",
            "FPS エンジン：Tier T{0} · アクター {1} · 影 {2} · ライト {3}",
            "FPS 엔진: 티어 T{0} · 액터 {1} · 그림자 {2} · 광원 {3}",
            "Motor FPS: Nível T{0} · atores {1} · sombras {2} · luzes {3}"),
        ["status.deep.restored"] = new("Глубокий движок FPS восстановлен · настройки игры возвращены",
            "Deep FPS engine restored · original game settings reinstated",
            "Moteur FPS restauré · réglages d'origine rétablis",
            "Deep-FPS-Engine zurückgesetzt · Originalwerte wiederhergestellt",
            "Motor FPS restaurado · ajustes originales recuperados",
            "深度 FPS 引擎已还原 · 已恢复游戏原始设置",
            "ディープ FPS エンジンを復元しました",
            "딥 FPS 엔진 복원 완료 · 기본 설정으로 되돌렸습니다",
            "Motor FPS restaurado · ajustes originais recuperados"),
        ["hud.low.tag"] = new("1%↓", "1%L", "1%B", "1%L", "1%B", "1%低", "1%低", "1%하", "1%B"),
        ["hud.tier.tag"] = new("T", "T", "P", "S", "N", "T", "T", "T", "N"),

        // Upscaler, Frame Pacing & HDRP FrameSettings pass culling (v1.2.0 / v0.10.0)
        ["status.upscale.off"] = new("Апскейл и HDRP-проходы: исходные настройки игры",
            "Upscaler & HDRP passes: original game settings",
            "Upscaling et passes HDRP : réglages d'origine",
            "Upscaling & HDRP-Passes: Originalwerte",
            "Escalado y pases HDRP: ajustes originales",
            "超分与 HDRP 通道：游戏原版设置",
            "アップスケール・HDRPパス：標準設定",
            "업스케일 및 HDRP 패스: 게임 기본값",
            "Upscale e passes HDRP: ajustes originais"),
        ["status.upscale.active"] = new("Апскейл: {0} {1}% · HDRP-проходов выкл: {2}",
            "Upscale: {0} {1}% · HDRP passes off: {2}",
            "Upscale : {0} {1}% · passes HDRP off : {2}",
            "Upscale: {0} {1}% · HDRP-Passes aus: {2}",
            "Escalado: {0} {1}% · pases HDRP off: {2}",
            "超分：{0} {1}% · 关闭 HDRP 通道：{2}",
            "アップスケール：{0} {1}% · HDRPオフ：{2}",
            "업스케일: {0} {1}% · HDRP 패스 끔: {2}",
            "Upscale: {0} {1}% · passes HDRP off: {2}"),

        ["card.upscale.title"] = new("Нативный HDRP-апскейл",
            "Native HDRP Upscaling",
            "Upscaling HDRP natif",
            "Natives HDRP-Upscaling",
            "Escalado HDRP nativo",
            "原生 HDRP 超分辨率",
            "ネイティブ HDRP 超解像",
            "네이티브 HDRP 업스케일",
            "Upscaling HDRP nativo"),
        ["upscale.hw.line"] = new("Оборудование: DLSS SR {0} · FSR 2 {1} · STP {2} · Native FG: {3}",
            "Hardware: DLSS SR {0} · FSR 2 {1} · STP {2} · Native FG: {3}",
            "Matériel : DLSS SR {0} · FSR 2 {1} · STP {2} · Native FG : {3}",
            "Hardware: DLSS SR {0} · FSR 2 {1} · STP {2} · Native FG: {3}",
            "Hardware: DLSS SR {0} · FSR 2 {1} · STP {2} · Native FG: {3}",
            "硬件检测：DLSS SR {0} · FSR 2 {1} · STP {2} · 原生帧生成：{3}",
            "環境検出：DLSS SR {0} · FSR 2 {1} · STP {2} · Native FG：{3}",
            "하드웨어: DLSS SR {0} · FSR 2 {1} · STP {2} · 네이티브 FG: {3}",
            "Hardware: DLSS SR {0} · FSR 2 {1} · STP {2} · Native FG: {3}"),
        ["upscale.hw.yes"] = new("да", "yes", "oui", "ja", "sí", "支持", "対応", "지원", "sim"),
        ["upscale.hw.no"] = new("нет", "no", "non", "nein", "no", "不支持", "非対応", "미지원", "não"),
        ["upscale.hw.fgna"] = new("нет в SR2 DX11", "not in SR2 DX11", "absent (SR2 DX11)", "nicht in SR2 DX11", "no en SR2 DX11", "SR2 DX11 无", "SR2 DX11 非搭載", "SR2 DX11 미지원", "ausente (SR2 DX11)"),
        ["upscale.method"] = new("Метод:", "Method:", "Méthode :", "Methode:", "Método:", "方案：", "方式：", "방식:", "Método:"),
        ["upscale.preset"] = new("Пресет:", "Preset:", "Préréglage :", "Preset:", "Perfil:", "预设：", "プリセット：", "프리셋:", "Perfil:"),
        ["upscale.preset.native"] = new("Native AA", "Native AA", "Native AA", "Native AA", "Native AA", "原生抗锯齿", "ネイティブAA", "네이티브 AA", "Native AA"),
        ["upscale.preset.quality"] = new("Качество", "Quality", "Qualité", "Qualität", "Calidad", "质量", "品質", "품질", "Qualidade"),
        ["upscale.preset.balanced"] = new("Баланс", "Balanced", "Équilibré", "Ausgew.", "Equilib.", "平衡", "バランス", "균형", "Equilib."),
        ["upscale.preset.perf"] = new("Произв.", "Perf", "Perf", "Leistung", "Rendim.", "性能", "性能", "성능", "Desemp."),
        ["upscale.preset.ultra"] = new("Ультра", "Ultra", "Ultra", "Ultra", "Ultra", "超性能", "ウルトラ", "울트라", "Ultra"),
        ["upscale.preset.custom"] = new("Свой", "Custom", "Perso", "Eigener", "Pers.", "自定义", "カスタム", "사용자", "Custom"),
        ["upscale.scale"] = new("Масштаб 3D:", "3D Scale:", "Échelle 3D :", "3D-Skala:", "Escala 3D:", "3D 比例：", "3D 解像度：", "3D 배율:", "Escala 3D:"),
        ["upscale.sharp"] = new("Резкость:", "Sharpness:", "Netteté :", "Schärfe:", "Nitidez:", "锐化：", "シャープ：", "선명도:", "Nitidez:"),
        ["upscale.live.active"] = new("3D рендер: {0}×{1} → {2}×{3} ({4}%) · интерфейс 100%",
            "3D render: {0}×{1} → {2}×{3} ({4}%) · UI 100%",
            "Rendu 3D : {0}×{1} → {2}×{3} ({4}%) · UI 100%",
            "3D-Render: {0}×{1} → {2}×{3} ({4}%) · UI 100%",
            "Render 3D: {0}×{1} → {2}×{3} ({4}%) · UI 100%",
            "3D 渲染：{0}×{1} → {2}×{3}（{4}%）· 界面 100%",
            "3D 描画：{0}×{1} → {2}×{3} ({4}%) · UI 100%",
            "3D 렌더: {0}×{1} → {2}×{3} ({4}%) · UI 100%",
            "Render 3D: {0}×{1} → {2}×{3} ({4}%) · UI 100%"),
        ["upscale.live.off"] = new("3D рендер: родное разрешение {0}×{1} (100%) · интерфейс 100%",
            "3D render: native {0}×{1} (100%) · UI 100%",
            "Rendu 3D : natif {0}×{1} (100%) · UI 100%",
            "3D-Render: nativ {0}×{1} (100%) · UI 100%",
            "Render 3D: nativo {0}×{1} (100%) · UI 100%",
            "3D 渲染：原生分辨率 {0}×{1}（100%）· 界面 100%",
            "3D 描画：ネイティブ {0}×{1} (100%) · UI 100%",
            "3D 렌더: 네이티브 {0}×{1} (100%) · UI 100%",
            "Render 3D: nativo {0}×{1} (100%) · UI 100%"),
        ["upscale.live.blocked"] = new("HDRP-апскейл недоступен в этой сборке ({0})",
            "HDRP upscaling unavailable in this build ({0})",
            "Upscaling HDRP indisponible ({0})",
            "HDRP-Upscaling nicht verfügbar ({0})",
            "Escalado HDRP no disponible ({0})",
            "此版本暂不支持 HDRP 超分（{0}）",
            "このビルドでは HDRP アップスケール不可 ({0})",
            "이 빌드에서 HDRP 업스케일 불가 ({0})",
            "Upscaling HDRP indisponível ({0})"),
        ["upscale.hint"] = new("Снижает разрешение только 3D-камеры, оставляя UI и шрифты 100% чёткими. DLSS/FSR 2 на 100% работают как DLAA / Native AA.",
            "Scales only the 3D camera while keeping UI & fonts 100% native sharp. DLSS/FSR 2 at 100% act as DLAA / Native AA.",
            "Réduit uniquement la caméra 3D ; l'UI reste nette à 100 %. DLSS/FSR 2 à 100 % fonctionnent en DLAA / Native AA.",
            "Skaliert nur die 3D-Kamera; UI bleibt 100 % scharf. DLSS/FSR 2 bei 100 % arbeiten als DLAA / Native AA.",
            "Escala solo la cámara 3D manteniendo la UI al 100 %. DLSS/FSR 2 al 100 % actúan como DLAA / Native AA.",
            "仅缩放 3D 渲染分辨率，界面与字体保持 100% 原生清晰。DLSS/FSR 2 设 100% 即 DLAA / 原生抗锯齿。",
            "3Dカメラのみ縮小し、UIと文字は100%鮮明に維持。100%設定のDLSS/FSR 2はDLAA/Native AAとして動作します。",
            "3D 카메라만 스케일링하며 UI·글꼴은 100% 선명하게 유지됩니다. 100% DLSS/FSR 2는 DLAA/Native AA로 동작합니다.",
            "Escala apenas a câmera 3D, mantendo a UI 100% nítida. DLSS/FSR 2 em 100% funcionam como DLAA / Native AA."),

        ["card.pacing.title"] = new("Плавность кадров и генерация кадров (FG)",
            "Frame Pacing & Frame Generation Companion",
            "Cadence d'images & Frame Generation (FG)",
            "Frame-Pacing & Frame-Generation-Begleiter",
            "Ritmo de cuadros y Frame Generation (FG)",
            "低延迟帧步调与帧生成辅助（FG）",
            "フレームペーシング・フレーム生成連携 (FG)",
            "프레임 페이싱 및 프레임 생성(FG) 보조",
            "Ritmo de quadros e Frame Generation (FG)"),
        ["pacing.lowlat.on"] = new("Чистые кадры FG (без Blur / DoF / Grain): ВКЛ",
            "FG Clean Frames (No Blur / DoF / Grain): ON",
            "Images propres FG (sans Blur/DoF/Grain) : OUI",
            "FG-Klare Frames (ohne Blur/DoF/Grain): AN",
            "Cuadros limpios FG (sin Blur/DoF/Grain): SÍ",
            "FG 纯净帧（去模糊/景深/噪点）：开",
            "FG クリーンフレーム (ブラー/DoF無)：ON",
            "FG 클린 프레임 (블러/DoF/그레인 끔): 켜짐",
            "Quadros limpos FG (sem Blur/DoF/Grain): LIG"),
        ["pacing.lowlat.off"] = new("Чистые кадры FG (без Blur / DoF / Grain): ВЫКЛ",
            "FG Clean Frames (No Blur / DoF / Grain): OFF",
            "Images propres FG (sans Blur/DoF/Grain) : NON",
            "FG-Klare Frames (ohne Blur/DoF/Grain): AUS",
            "Cuadros limpios FG (sin Blur/DoF/Grain): NO",
            "FG 纯净帧（去模糊/景深/噪点）：关",
            "FG クリーンフレーム (ブラー/DoF無)：OFF",
            "FG 클린 프레임 (블러/DoF/그레인 끔): 꺼짐",
            "Quadros limpos FG (sem Blur/DoF/Grain): DES"),
        ["pacing.adrs.on"] = new("Адаптивный DRS (Авто-FPS → масштаб 3D): ВКЛ",
            "Adaptive DRS (Auto-FPS → 3D Scale): ON",
            "DRS adaptatif (Auto-FPS → Échelle 3D) : OUI",
            "Adaptives DRS (Auto-FPS → 3D-Skala): AN",
            "DRS adaptativo (Auto-FPS → Escala 3D): SÍ",
            "自适应 DRS（自动 FPS → 3D 缩放）：开",
            "動的 DRS（自動 FPS → 3D 解像度）：ON",
            "적응형 DRS (자동 FPS → 3D 배율): 켜짐",
            "DRS adaptativo (Auto-FPS → Escala 3D): LIG"),
        ["pacing.adrs.off"] = new("Адаптивный DRS (Авто-FPS → масштаб 3D): ВЫКЛ",
            "Adaptive DRS (Auto-FPS → 3D Scale): OFF",
            "DRS adaptatif (Auto-FPS → Échelle 3D) : NON",
            "Adaptives DRS (Auto-FPS → 3D-Skala): AUS",
            "DRS adaptativo (Auto-FPS → Escala 3D): NO",
            "自适应 DRS（自动 FPS → 3D 缩放）：关",
            "動的 DRS（自動 FPS → 3D 解像度）：OFF",
            "적응형 DRS (자동 FPS → 3D 배율): 꺼짐",
            "DRS adaptativo (Auto-FPS → Escala 3D): DES"),
        ["pacing.fg.note"] = new("В SR2 (DX11) нет DLL нативной FG · для Smooth Motion / AFMF 2 / Lossless Scaling отключите VSync и включите чистые кадры",
            "SR2 (DX11) has no native FG DLLs · for Smooth Motion / AFMF 2 / Lossless Scaling, turn VSync off & enable Clean Frames",
            "SR2 (DX11) n'a pas de DLL FG · pour Smooth Motion / AFMF 2 / Lossless Scaling, coupez VSync et activez Images propres",
            "SR2 (DX11) hat keine FG-DLLs · für Smooth Motion / AFMF 2 / Lossless Scaling VSync aus & Klare Frames aktivieren",
            "SR2 (DX11) no trae DLL FG · para Smooth Motion / AFMF 2 / Lossless Scaling desactiva VSync y activa Cuadros limpios",
            "SR2 (DX11) 无原生帧生成 DLL · 使用 Smooth Motion / AFMF 2 / Lossless Scaling 时请关垂直同步并开启纯净帧",
            "SR2 (DX11) はネイティブ FG 非搭載 · Smooth Motion / AFMF 2 / Lossless Scaling 利用時は VSync オフ＋クリーンフレーム推奨",
            "SR2(DX11)는 네이티브 FG 미지원 · Smooth Motion / AFMF 2 / Lossless Scaling 사용 시 VSync 끄기 및 클린 프레임 권장",
            "SR2 (DX11) não tem DLL FG · para Smooth Motion / AFMF 2 / Lossless Scaling, desligue VSync e ative Quadros limpos"),
        ["pacing.hint"] = new("Отключает Motion Blur, DoF, Film Grain и аберрации в камере HDRP — без просадки FPS и без артефактов интерполяции FG.",
            "Disables Motion Blur, DoF, Film Grain & CA in HDRP — improves base FPS and prevents driver/external FG interpolation artifacts.",
            "Coupe Motion Blur, DoF, Film Grain et AC dans HDRP — améliore les FPS de base et évite les artefacts FG.",
            "Deaktiviert Motion Blur, DoF, Film Grain & CA in HDRP — erhöht Basis-FPS und verhindert FG-Interpolationsartefakte.",
            "Desactiva Motion Blur, DoF, grano y AC en HDRP — mejora FPS base y evita artefactos de interpolación FG.",
            "在 HDRP 相机中关闭动态模糊、景深、胶片颗粒与色差——不降帧反而提速，且消除驱动/外部帧生成重影。",
            "HDRPのモーションブラー・DoF・グレイン・色収差を無効化。FPS低下なしでFG補間アーティファクトを防ぎます。",
            "HDRP에서 모션 블러·피사계 심도·그레인·색수차를 꺼 기본 FPS를 높이고 FG 보간 아티팩트를 방지합니다.",
            "Desativa Motion Blur, DoF, granulação e AC no HDRP — melhora o FPS base e evita artefatos de interpolação FG."),

        ["card.passes.title"] = new("HDRP RenderGraph проходы (FrameSettings камеры)",
            "HDRP RenderGraph Passes (Camera FrameSettings)",
            "Passes RenderGraph HDRP (FrameSettings caméra)",
            "HDRP-RenderGraph-Passes (Kamera-FrameSettings)",
            "Pases RenderGraph HDRP (FrameSettings cámara)",
            "HDRP 渲染通道裁剪（相机 FrameSettings）",
            "HDRP RenderGraph パス削減（カメラ FrameSettings）",
            "HDRP RenderGraph 패스 절감 (카메라 FrameSettings)",
            "Passes RenderGraph HDRP (FrameSettings câmera)"),
        ["passes.hint"] = new("Нажмите для отключения прохода в HDRP (подсвечено = ВЫКЛ). 100% обратимо.",
            "Click to cull an HDRP camera render pass (highlighted = OFF). 100% reversible.",
            "Cliquez pour couper une passe HDRP (surligné = NON). 100 % réversible.",
            "Klicken zum Abschalten eines HDRP-Passes (markiert = AUS). 100 % umkehrbar.",
            "Pulsa para desactivar un pase HDRP (resaltado = NO). 100 % reversible.",
            "点击关闭对应 HDRP 渲染通道（高亮 = 已关闭），100% 可还原。",
            "クリックで HDRP 描画パスを無効化（強調 = OFF）。100% 復元可能。",
            "클릭하여 HDRP 렌더 패스를 끕니다(강조 = 끔). 100% 복원 가능.",
            "Clique para desativar um passe HDRP (destacado = DES). 100% reversível."),
        ["pass.ssr"] = new("SSR отражения", "SSR Reflections", "SSR Reflets", "SSR-Reflexionen", "Reflejos SSR", "SSR 反射", "SSR 反射", "SSR 반사", "Reflexos SSR"),
        ["pass.ssao"] = new("SSAO тени", "SSAO Occlusion", "SSAO Ombres", "SSAO-Schatten", "Oclusión SSAO", "SSAO 环境光遮蔽", "SSAO 遮蔽", "SSAO 차폐", "Oclusão SSAO"),
        ["pass.ssgi"] = new("SSGI свет", "SSGI Indirect", "SSGI Indirect", "SSGI-Licht", "Luz SSGI", "SSGI 全局光照", "SSGI 間接光", "SSGI 간접광", "Luz SSGI"),
        ["pass.contact"] = new("Контакт-тени", "Contact Shadows", "Ombres contact", "Kontaktschatten", "Sombras contacto", "接触阴影", "コンタクト影", "접촉 그림자", "Sombras contato"),
        ["pass.sss"] = new("Светопропускание", "Light Transmission", "Transmission", "Lichtdurchlass", "Transmisión", "透射光效", "光透過 (Transm.)", "빛 투과", "Transmissão"),
        ["pass.vol"] = new("Объёмный свет", "Volumetrics", "Volumétrique", "Volumetrik", "Volumétricos", "体积光效", "ボリューメトリクス", "볼류메트릭", "Volumétricos"),
        ["pass.clouds"] = new("Объёмн. облака", "Vol. Clouds", "Nuages vol.", "Vol.-Wolken", "Nubes vol.", "体积云", "立体雲", "볼류메트릭 구름", "Nuvens vol."),
        ["pass.decals"] = new("Декали", "Decals", "Décalques", "Decals", "Calcomanías", "贴花 Decals", "デカール", "데칼", "Decalques"),
        ["pass.distort"] = new("Искажения/прелом.", "Distortion/Refract", "Distorsion/Réfr.", "Verzerrung/Refr.", "Distorsión/Refr.", "扭曲与折射", "歪み・屈折", "왜곡/굴절", "Distorção/Refr."),
        ["pass.postlite"] = new("PostFX Lite", "PostFX Lite", "PostFX Lite", "PostFX Lite", "PostFX Lite", "精简后期 PostFX", "PostFX 軽量化", "PostFX 라이트", "PostFX Lite"),
        ["pass.bloom"] = new("Bloom свечение", "Bloom", "Bloom", "Bloom", "Bloom", "泛光 Bloom", "ブルーム", "블룸", "Bloom"),
        ["pass.probes"] = new("Пробы отражений", "Refl. Probes", "Sondes reflets", "Refl.-Probes", "Sondas reflejo", "反射探针", "反射プローブ", "반사 프로브", "Sondas reflexo"),

        ["relief.upscale"] = new("Апскейл: {0} {1}% · HDRP выкл: {2} · FG-кадры: {3}",
            "Upscale: {0} {1}% · HDRP off: {2} · FG-Clean: {3}",
            "Upscale : {0} {1}% · HDRP off : {2} · FG : {3}",
            "Upscale: {0} {1}% · HDRP aus: {2} · FG-Klar: {3}",
            "Escalado: {0} {1}% · HDRP off: {2} · FG: {3}",
            "超分：{0} {1}% · HDRP 关：{2} · 纯净帧：{3}",
            "超解像：{0} {1}% · HDRP切：{2} · FG：{3}",
            "업스케일: {0} {1}% · HDRP 끔: {2} · FG: {3}",
            "Upscale: {0} {1}% · HDRP off: {2} · FG: {3}"),

        // Compact labels for 3-column Scene/HDRP top row
        ["card.hdrp.short"] = new("HDRP свет и туман", "HDRP Light & Fog", "Lumière & Brouil.", "HDRP Licht & Nebel", "Luz y niebla HDRP", "HDRP 光照与雾", "HDRP 光・霧", "HDRP 조명·안개", "Luz e névoa HDRP"),
        ["card.layers.short"] = new("Слои, рельеф и качество", "Layers, Terrain & Quality", "Couches & Qualité", "Layer & Qualität", "Capas y calidad", "层级、地形与画质", "レイヤー・品質", "레이어·지형·품질", "Camadas e qualidade"),
        ["cull.layers.label"] = new("Слои:", "Layers:", "Couches :", "Layer:", "Capas:", "层级：", "レイヤー：", "레이어:", "Camadas:"),
        ["qual.skin.short"] = new("Кости:", "Bones:", "Os :", "Knochen:", "Huesos:", "骨骼：", "ボーン：", "본:", "Ossos:"),
        ["qual.aa.short"] = new("AA:", "AA:", "AA :", "AA:", "AA:", "抗锯齿：", "AA：", "AA:", "AA:"),
        ["qual.fast.on"] = new("Флаги: ВКЛ", "Flags: ON", "Flags : OUI", "Flags: AN", "Flags: SÍ", "优化: 开", "高速: ON", "플래그: 켜짐", "Flags: LIG"),
        ["qual.fast.off"] = new("Флаги: ВЫКЛ", "Flags: OFF", "Flags : NON", "Flags: AUS", "Flags: NO", "优化: 关", "高速: OFF", "플래그: 꺼짐", "Flags: DES"),
        ["hdrp.cascades.short"] = new("Каскады:", "Cascades:", "Cascades :", "Kaskaden:", "Cascadas:", "级联：", "カスケード：", "캐스케이드:", "Cascatas:"),
        ["cull.terrain.short"] = new("Рельеф:", "Terrain:", "Terrain :", "Terrain:", "Terreno:", "地形：", "地形：", "지형:", "Terreno:"),
    };

    internal static string T(string key) => For(key, Loc.Language);

    internal static string For(string key, string language)
    {
        if (string.IsNullOrEmpty(key)) return "";
        return Entries.TryGetValue(key, out var e) ? e.For(language ?? "en") : key;
    }

    internal static string Format(string key, params object[] args) =>
        string.Format(System.Globalization.CultureInfo.InvariantCulture, T(key), args);

    internal static IReadOnlyCollection<string> AllKeys => Entries.Keys;

    internal static bool HasAllLanguages(string key)
    {
        if (!Entries.TryGetValue(key, out var e)) return false;
        foreach (string lang in SupportedLanguages)
        {
            string val = e.For(lang);
            if (string.IsNullOrWhiteSpace(val)) return false;
            if (lang != "ru")
            {
                for (int i = 0; i < val.Length; i++)
                    if (val[i] >= '\u0400' && val[i] <= '\u04FF') return false;
            }
        }
        return true;
    }
}
