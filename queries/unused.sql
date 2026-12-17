-- name: unused
-- answers: The records a plugin adds that nothing in it points at: leftovers and things never hooked up.
-- Every field of every record of the plugins named is looked at, script properties and conditions included.
-- A record is listed when it is the plugin's own and no other record of those plugins points at it.
-- Name a mod and its patches together (plugin=Mod.esm,Patch.esm): a link from either one counts.
-- Listed is not the same as unused. Check a row before deleting anything:
--   - Another plugin in Data may point at it: "refs" searches all of Data for one record.
--   - A script can fetch a record by its ID, and the game finds some records by itself.
--   - Record types that are too big to read whole are left out of the search, and the answer says which: a
--     record only they point at (an object placed in a cell) is then listed though it is used.
-- Record types the game uses without any link are left out unless all=1 asks for them: cells, worldspaces
-- and what is placed in them, navmeshes, quests, dialogue (topics, branches, lines) and scenes, story manager nodes, recipes and research
-- projects, game settings, default objects, loading screens, idle animations, addon nodes, planets and stars,
-- reference groups and layers, curve tables, gameplay options and sound keyword mappings.
-- param: plugin | text | needed | The plugin to read, by file name. Several with commas.
-- param: type | text | optional | One record type (Keyword) or signature (KYWD): only it is listed. Every type is still searched for links.
-- param: all | number | optional, default 0 | 1 lists the record types the game uses without a link too.
-- scope: plugins
-- reads: every type
-- column: FormKey | The record nothing points at.
-- column: Type | Its record type.
-- column: Sig | Its 4-letter signature.
-- column: EditorID | Its EditorID.
-- column: Name | Its in-game name, when it has one.
-- column: Remark | "the game uses this type without a link" for the types all=1 adds; otherwise empty.
-- column: Plugin | The plugin the row was read from.
-- example: plugin=SFBGS004.esm
CREATE TEMP TABLE unused_to AS SELECT DISTINCT ToKey AS k FROM Links WHERE FromKey <> ToKey;
CREATE INDEX unused_to_k ON unused_to(k COLLATE NOCASE);
SELECT f.FormKey, f.Type, f.Sig, f.EditorID, name(f.FormKey) AS Name,
       CASE WHEN f.Sig IN ('CELL','WRLD','REFR','ACHR','PGRE','PHZD','PMIS','PARW','PBEA','PFLA','PCON','PBAR','NAVM','NAVI',
                           'QUST','DIAL','DLBR','INFO','SCEN','SMBN','SMQN','SMEN','COBJ','RSPJ','GMST','DFOB','LSCR','IDLE','ADDN',
                           'PNDT','STDT','SUNP','RFGP','LAYR','CURV','GPOF','GPOG','KSSM')
            THEN 'the game uses this type without a link' ELSE '' END AS Remark,
       f.Plugin
FROM Forms f
WHERE f.IsOverride = 0
  AND (:type IS NULL OR f.Sig = :type)
  AND (:all = 1 OR f.Sig NOT IN ('CELL','WRLD','REFR','ACHR','PGRE','PHZD','PMIS','PARW','PBEA','PFLA','PCON','PBAR','NAVM','NAVI',
                                 'QUST','DIAL','DLBR','INFO','SCEN','SMBN','SMQN','SMEN','COBJ','RSPJ','GMST','DFOB','LSCR','IDLE','ADDN',
                                 'PNDT','STDT','SUNP','RFGP','LAYR','CURV','GPOF','GPOG','KSSM'))
  AND NOT EXISTS (SELECT 1 FROM unused_to u WHERE u.k = f.FormKey COLLATE NOCASE)
ORDER BY f.Plugin, f.Type, f.EditorID, f.FormKey;
