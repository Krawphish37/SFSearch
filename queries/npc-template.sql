-- name: npc-template
-- answers: Which record really supplies a part of an NPC (its factions, stats, inventory, ...) once its templates are followed.
-- An NPC record can say "take this part from my template". The record's own values for that part then don't count,
-- and the template can pass the question on to its own template, or be a leveled list that picks one of several NPCs.
-- The walk, for the part asked: while the record has the part's template flag, go to the template named for that
-- part (TemplateActors), or to the Default Template when none is named; a leveled list goes to each of its
-- entries. The record it ends on is the source. An NPC behind a leveled list has one source per possible pick.
-- It reads the load order, each record as the game uses it, so templates in masters are followed.
-- The second table, with a record or a pattern and part=Factions, lists the factions the sources hold.
-- param: record | text | optional | One NPC, by EditorID or FormKey.
-- param: pattern | pattern | optional | A part of the NPCs' EditorIDs (* stands for any text).
-- param: from | text | optional | Only the NPCs whose winning version is in this plugin, by file name.
-- param: part | text | optional, default Factions | Traits, Stats, Factions, SpellList, AiData, AiPackages, ModelOrAnimation, BaseData, Inventory, Script, DefPackList, AttackData, Keywords, ReactionRadius or CombatStyle.
-- scope: winners
-- column: FormKey | The NPC asked about.
-- column: EditorID | Its EditorID.
-- column: Part | The part asked for.
-- column: Source | The record the part really comes from. The NPC itself when it uses no template for the part.
-- column: SourceEditorID | That record's EditorID.
-- column: ViaList | The first leveled list the walk went through; empty when it met none.
-- column: Remark | "its own" when the NPC uses no template for the part; what is wrong when the walk can't end on an NPC; otherwise empty.
-- column: Faction | A faction the source holds.
-- column: FactionEditorID | That faction's EditorID.
-- column: Rank | The rank in it.
-- column: Plugin | The plugin the NPC's winning version was read from.
-- example: record=LvlCrimsonFleet_Boss part=Factions
CREATE TEMP TABLE nt_part AS
  SELECT 1 AS bit, 'Traits' AS part, 0 AS slot UNION ALL SELECT 2, 'Stats', 1 UNION ALL SELECT 4, 'Factions', 2 UNION ALL SELECT 8, 'SpellList', 3
  UNION ALL SELECT 16, 'AiData', 4 UNION ALL SELECT 32, 'AiPackages', 5 UNION ALL SELECT 64, 'ModelOrAnimation', 6
  UNION ALL SELECT 128, 'BaseData', 7 UNION ALL SELECT 256, 'Inventory', 8 UNION ALL SELECT 512, 'Script', 9
  UNION ALL SELECT 1024, 'DefPackList', 10 UNION ALL SELECT 2048, 'AttackData', 11 UNION ALL SELECT 4096, 'Keywords', 12
  UNION ALL SELECT 8192, 'ReactionRadius', 13 UNION ALL SELECT 16384, 'CombatStyle', 14;
CREATE TEMP TABLE nt_npc AS
  SELECT n.FormKey AS fk, n.EditorID AS ed, n.Plugin AS pl,
         CASE WHEN (n.UseTemplateActorsRaw & p.bit) <> 0 THEN 1 ELSE 0 END AS uses,
         coalesce(CASE p.slot WHEN 0 THEN n.TemplateActors_TraitTemplate WHEN 1 THEN n.TemplateActors_StatsTemplate
                              WHEN 2 THEN n.TemplateActors_FactionsTemplate WHEN 3 THEN n.TemplateActors_SpellListTemplate
                              WHEN 4 THEN n.TemplateActors_AiDataTemplate WHEN 5 THEN n.TemplateActors_AiPackagesTemplate
                              WHEN 6 THEN n.TemplateActors_ModelOrAnimationTemplate WHEN 7 THEN n.TemplateActors_BaseDataTemplate
                              WHEN 8 THEN n.TemplateActors_InventoryTemplate WHEN 9 THEN n.TemplateActors_ScriptTemplate
                              WHEN 10 THEN n.TemplateActors_DefPackListTemplate WHEN 11 THEN n.TemplateActors_AttackDataTemplate
                              WHEN 12 THEN n.TemplateActors_KeywordsTemplate WHEN 13 THEN n.TemplateActors_ReactionRadiusTemplate
                              ELSE n.TemplateActors_CombatStyleTemplate END, n.DefaultTemplate) AS nx
  FROM Npc n JOIN nt_part p ON lower(p.part) = lower(:part);
CREATE INDEX nt_npc_fk ON nt_npc(fk COLLATE NOCASE);
CREATE TEMP TABLE nt_lvl AS SELECT FormKey AS fk, Reference AS ref FROM LeveledNpc_Entries WHERE Reference IS NOT NULL;
CREATE INDEX nt_lvl_fk ON nt_lvl(fk COLLATE NOCASE);
CREATE TEMP TABLE nt_src AS
  WITH RECURSIVE walk(start, cur, via) AS (
    SELECT n.fk, n.nx, NULL FROM nt_npc n
    WHERE n.uses = 1
      AND (:record IS NULL OR n.fk = formkey(:record) COLLATE NOCASE)
      AND (:pattern IS NULL OR n.ed LIKE :pattern ESCAPE '\')
      AND (:from IS NULL OR n.pl = :from COLLATE NOCASE)
    UNION
    SELECT w.start, x.nx, w.via FROM walk w JOIN nt_npc x ON x.fk = w.cur COLLATE NOCASE AND x.uses = 1
    UNION
    SELECT w.start, l.ref, coalesce(w.via, w.cur) FROM walk w JOIN nt_lvl l ON l.fk = w.cur COLLATE NOCASE
  )
  SELECT w.start, w.cur AS src, w.via FROM walk w
  WHERE w.cur IS NULL
     OR (NOT EXISTS (SELECT 1 FROM nt_npc x WHERE x.fk = w.cur COLLATE NOCASE AND x.uses = 1)
         AND NOT EXISTS (SELECT 1 FROM nt_lvl l WHERE l.fk = w.cur COLLATE NOCASE))
  UNION
  SELECT n.fk, n.fk, NULL FROM nt_npc n
  WHERE n.uses = 0
    AND (:record IS NULL OR n.fk = formkey(:record) COLLATE NOCASE)
    AND (:pattern IS NULL OR n.ed LIKE :pattern ESCAPE '\')
    AND (:from IS NULL OR n.pl = :from COLLATE NOCASE);
CREATE INDEX nt_src_start ON nt_src(start COLLATE NOCASE);
-- table: The source of the part
SELECT n.fk AS FormKey, n.ed AS EditorID, (SELECT part FROM nt_part WHERE lower(part) = lower(:part)) AS Part,
       s.src AS Source, edid(s.src) AS SourceEditorID, coalesce(edid(s.via), s.via, '') AS ViaList,
       CASE WHEN s.src = n.fk COLLATE NOCASE AND n.uses = 0 THEN 'its own'
            WHEN s.src IS NULL THEN 'the template flag is set but no template is named'
            WHEN versions(s.src) IS NULL THEN 'no plugin in Data has the template'
            WHEN type(s.src) = 'LeveledNpc' THEN 'a leveled list with no entries'
            WHEN type(s.src) <> 'Npc' THEN 'the template is a ' || type(s.src) || ', not an NPC'
            ELSE '' END AS Remark,
       n.pl AS Plugin
FROM nt_src s JOIN nt_npc n ON n.fk = s.start COLLATE NOCASE
ORDER BY n.ed, n.fk, SourceEditorID, s.src;
-- table: The factions the sources hold
-- when: record, pattern
SELECT n.fk AS FormKey, n.ed AS EditorID, s.src AS Source, edid(s.src) AS SourceEditorID,
       f.Faction, edid(f.Faction) AS FactionEditorID, f.Rank
FROM nt_src s JOIN nt_npc n ON n.fk = s.start COLLATE NOCASE
     JOIN Npc_Factions f ON f.FormKey = s.src
WHERE lower(:part) = 'factions'
ORDER BY n.ed, n.fk, SourceEditorID, s.src, f.Idx;
