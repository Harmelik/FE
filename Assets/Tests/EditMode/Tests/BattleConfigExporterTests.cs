using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using FE.Battle;
using FE.Core.Config;
using FE.Editor.ConfigExporter;
using NUnit.Framework;
using UnityEngine;

namespace FE.Tests
{
    public class BattleConfigExporterTests
    {
        [TearDown]
        public void TearDown()
        {
            Config.Clear();
        }

        [Test]
        public void ExportRealSkillWorkbook_SucceedsAndProduces29PassivesJson()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string designDataDir = Path.Combine(projectRoot, "DesignData");
            string tempDir = CreateTempDir();

            try
            {
                string jsonOutDir = Path.Combine(tempDir, "Json");
                string csOutPath = Path.Combine(tempDir, "GameConfigs.Generated.cs");

                ConfigExportResult result = ExcelConfigExporter.ExportAll(designDataDir, jsonOutDir, csOutPath);

                Assert.IsTrue(result.Success, "Export failed: " + string.Join("; ", result.Errors));
                Assert.AreEqual(1, result.WorkbookCount);
                Assert.AreEqual(3, result.EnumCount);
                Assert.AreEqual(1, result.SheetCount);
                Assert.AreEqual(29, result.TotalRowCount);
                Assert.IsTrue(File.Exists(Path.Combine(jsonOutDir, "Passive.json")));
                Assert.IsTrue(File.Exists(csOutPath));
            }
            finally
            {
                DeleteDirSafe(tempDir);
            }
        }

        [Test]
        public void LubanConfig_LoadsAllCoreTablesAndCrossReferencesFromResources()
        {
            Config.Clear();
            Assert.IsFalse(Config.IsLoaded);

            BattleConfigLoader.Reload();

            Assert.IsTrue(Config.IsLoaded);
            Assert.IsNotNull(Config.GlobalConst);
            Assert.AreEqual(10, Config.GlobalConst.BaseDeckSize);
            Assert.AreEqual(3, Config.GlobalConst.BasicCardMaxCopies);
            Assert.AreEqual(1, Config.GlobalConst.NonBasicCardMaxCopies);
            Assert.AreEqual(3, Config.GlobalConst.MaxFieldConstructs);
            Assert.AreEqual(2, Config.GlobalConst.MinLevelUpStatGains);
            Assert.AreEqual(2, Config.GlobalConst.MaxCrossClassPassives);
            Assert.AreEqual(30, Config.GlobalConst.ExpKillBase);
            Assert.AreEqual(5, Config.GlobalConst.ExpLevelDiffStep);
            Assert.AreEqual(20, Config.GlobalConst.ExpBossKillBonus);
            Assert.AreEqual(30, Config.GlobalConst.ExpEnemyChipCap);
            Assert.AreEqual(80, Config.GlobalConst.ExpBossChipCap);
            Assert.AreEqual(100, Config.GlobalConst.ExpSupportPerStageCap);
            Assert.AreEqual(10, Config.GlobalConst.MasteryPerCombat);
            Assert.AreEqual(10, Config.GlobalConst.MasteryKillBonus);

            Assert.AreEqual(3, Config.Difficulty.Count);
            Assert.AreEqual(8, Config.Difficulty.Get(1).RewindLimit);
            Assert.AreEqual(3, Config.Difficulty.Get(3).RewindLimit);

            Assert.AreEqual(29, Config.Passive.Count);
            PassiveConfig p1 = Config.Passive.Get(1);
            Assert.AreEqual("不动如山", p1.Name);
            Assert.AreEqual(PassiveCategory.Class, p1.Category);
            Assert.AreEqual("职业", p1.Category.GetDisplayName());
            Assert.AreEqual("ImmuneToBreak", p1.Behavior);

            PassiveConfig p21 = Config.Passive.Get(21);
            Assert.AreEqual("援护阵型", p21.Name);
            Assert.AreEqual(PassiveScope.AuraAllies, p21.Scope);
            Assert.AreEqual("友军光环", p21.Scope.GetDisplayName());
            Assert.AreEqual(2, p21.Args["phyDef"]);
            Assert.AreEqual(2, p21.Args["magicDef"]);

            Assert.GreaterOrEqual(Config.CardEffect.Count, 56);
            Assert.AreEqual(2, Config.FieldConstruct.Count);
            FieldConstructConfig cannon = Config.FieldConstruct.Get(1);
            Assert.AreEqual("攻城重炮", cannon.Name);
            Assert.AreEqual(3, cannon.MaxUses);
            Assert.IsFalse(cannon.CanMove);
            Assert.IsTrue(cannon.IsDestructible);

            Assert.GreaterOrEqual(Config.Card.Count, 54);
            CardConfig shield0 = Config.Card.Get(2001);
            CardConfig shield2 = Config.Card.Get(2002);
            Assert.AreEqual(shield0.UpgradeGroup, shield2.UpgradeGroup);
            Assert.AreEqual(2, shield2.XpLevel);
            CardConfig cannonCard = Config.Card.Get(2003);
            Assert.AreEqual(1, cannonCard.ConstructId);
            Assert.AreSame(cannon, cannonCard.ConstructId_Ref);
            Assert.IsTrue(cannonCard.ExhaustOnPlay);

            Assert.GreaterOrEqual(Config.Class.Count, 7);
            Assert.GreaterOrEqual(Config.Character.Count, 9);
            CharacterConfig hero = Config.Character.Get(1001);
            Assert.AreEqual(8, hero.BaseStats.Build);
            Assert.GreaterOrEqual(Config.Commander.Count, 3);
            CommanderConfig cmd2 = Config.Commander.Get(1002);
            Assert.AreEqual(CardColorCfg.Red, cmd2.Allowances[0].Color);
            Assert.AreEqual(3, cmd2.Allowances[0].MaxXpLevel);
            Assert.AreEqual(CardColorCfg.Green, cmd2.Allowances[1].Color);
            Assert.AreEqual(3, cmd2.Allowances[1].MaxXpLevel);

            Assert.GreaterOrEqual(Config.Weapon.Count, 9);
            WeaponConfig crossbow = Config.Weapon.Get(1005);
            Assert.AreEqual(WeaponCategoryCfg.Crossbow, crossbow.Category);
            WeaponConfig musket = Config.Weapon.Get(1098);
            Assert.AreEqual(WeaponCategoryCfg.Crossbow, musket.Category);
            Assert.AreEqual(4, musket.MaxRange);
            Assert.Contains(1001, musket.ExclusiveCharacterIds);
            WeaponConfig prf = Config.Weapon.Get(1099);
            Assert.AreEqual(6, prf.Weight);
            Assert.Contains(1001, prf.ExclusiveCharacterIds);
            Assert.GreaterOrEqual(Config.Item.Count, 6);

            Assert.GreaterOrEqual(Config.Stage.Count, 2);
            StageConfig stage1 = Config.Stage.Get(1);
            Assert.IsNotNull(stage1);
            Assert.AreEqual(4, stage1.MaxDeployCount);
            Assert.AreEqual(2, stage1.NextStageId);
            StageConfig stage2 = Config.Stage.Get(2);
            Assert.IsNotNull(stage2);
            Assert.AreEqual(5, stage2.MaxDeployCount);
            Assert.AreEqual(StageObjectiveTypeCfg.Rout, stage2.ObjectiveType);
        }

        [Test]
        public void Exporter_SupportsPrimitivesArraysMapsRefsAndTwoColEnums_InTempWorkbook()
        {
            string tempDir = CreateTempDir();
            try
            {
                string designDir = Path.Combine(tempDir, "Design");
                string jsonOutDir = Path.Combine(tempDir, "Json");
                string csOutPath = Path.Combine(tempDir, "GameConfigs.Generated.cs");
                Directory.CreateDirectory(designDir);

                WriteSyntheticWorkbook(
                    Path.Combine(designDir, "TestData.xlsx"),
                    new List<SyntheticSheet>
                    {
                        new SyntheticSheet(
                            "~ElementType",
                            new List<List<string>>
                            {
                                new List<string> { "Fire", "火" },
                                new List<string> { "Ice", "冰" }
                            }),
                        new SyntheticSheet(
                            "#DesignerNotes",
                            new List<List<string>>
                            {
                                new List<string> { "Ignored sheet content" }
                            }),
                        new SyntheticSheet(
                            "Effect",
                            new List<List<string>>
                            {
                                new List<string> { "int", "string" },
                                new List<string> { "id", "label" },
                                new List<string> { "编号", "名称" },
                                new List<string> { "101", "Burn" },
                                new List<string> { "102", "Chill" }
                            }),
                        new SyntheticSheet(
                            "Hero",
                            new List<List<string>>
                            {
                                // Note Col 7 has empty type -> skipped as designer note column
                                new List<string> { "int", "string", "float", "bool", "ElementType", "ref:Effect[]", "map<ElementType,int>", "" },
                                new List<string> { "id", "name", "critRate", "isBoss", "elem", "effectIds", "resists", "" },
                                new List<string> { "编号", "姓名", "暴击", "首领", "元素", "效果列表", "抗性", "备注" },
                                new List<string> { "# 分隔注释行", "", "", "", "", "", "", "" },
                                // Sparse: resists empty ("") -> empty dict
                                new List<string> { "1", "艾琳", "12.5", "是", "火", "101|102", "", "忽略" },
                                new List<string> { "2", "卡尔", "0", "false", "2", "102", "火:20|Ice:-10", "数值测试" }
                            })
                    });

                ConfigExportResult result = ExcelConfigExporter.ExportAll(designDir, jsonOutDir, csOutPath);

                Assert.IsTrue(result.Success, "Synthetic export failed: " + string.Join("; ", result.Errors));
                Assert.AreEqual(1, result.EnumCount);
                Assert.AreEqual(2, result.SheetCount);
                Assert.AreEqual(4, result.TotalRowCount);

                string heroJson = File.ReadAllText(Path.Combine(jsonOutDir, "Hero.json"), Encoding.UTF8);
                List<Dictionary<string, object>> rows = ConfigJsonReader.ParseRowArray(heroJson);
                Assert.AreEqual(2, rows.Count);
                Assert.AreEqual("Fire", ConfigJsonReader.ReadString(rows[0], "elem"));
                Assert.IsTrue(ConfigJsonReader.ReadBool(rows[0], "isBoss"));
                Assert.AreEqual(12.5f, ConfigJsonReader.ReadFloat(rows[0], "critRate"), 0.001f);
                IReadOnlyList<int> effectIds0 = ConfigJsonReader.ReadArray(rows[0], "effectIds", ConfigJsonReader.ToInt);
                Assert.AreEqual(2, effectIds0.Count);
                Assert.AreEqual(101, effectIds0[0]);
                Assert.AreEqual(102, effectIds0[1]);

                IReadOnlyDictionary<string, int> resists1 = ConfigJsonReader.ReadMap(rows[1], "resists", k => k, ConfigJsonReader.ToInt);
                Assert.AreEqual(20, resists1["Fire"]);
                Assert.AreEqual(-10, resists1["Ice"]);
                Assert.IsFalse(rows[0].ContainsKey("备注"));

                string csText = File.ReadAllText(csOutPath, Encoding.UTF8);
                StringAssert.Contains("public enum ElementType", csText);
                StringAssert.Contains("Fire = 1", csText);
                StringAssert.Contains("Ice = 2", csText);
                StringAssert.Contains("public sealed class HeroConfig", csText);
            }
            finally
            {
                DeleteDirSafe(tempDir);
            }
        }

        [Test]
        public void Exporter_ReportsExactDiagnostics_OnInvalidEnumDuplicateIdAndBrokenRef()
        {
            string tempDir = CreateTempDir();
            try
            {
                string designDir = Path.Combine(tempDir, "Design");
                string jsonOutDir = Path.Combine(tempDir, "Json");
                string csOutPath = Path.Combine(tempDir, "GameConfigs.Generated.cs");
                Directory.CreateDirectory(designDir);

                WriteSyntheticWorkbook(
                    Path.Combine(designDir, "Broken.xlsx"),
                    new List<SyntheticSheet>
                    {
                        new SyntheticSheet(
                            "~Tag",
                            new List<List<string>>
                            {
                                new List<string> { "1", "Alpha", "甲" }
                            }),
                        new SyntheticSheet(
                            "Target",
                            new List<List<string>>
                            {
                                new List<string> { "int", "string" },
                                new List<string> { "id", "name" },
                                new List<string> { "编号", "名称" },
                                new List<string> { "10", "Valid" }
                            }),
                        new SyntheticSheet(
                            "Unit",
                            new List<List<string>>
                            {
                                new List<string> { "int", "Tag", "ref:Target" },
                                new List<string> { "id", "tag", "targetId" },
                                new List<string> { "编号", "标签", "目标" },
                                new List<string> { "1", "InvalidTag", "10" },
                                new List<string> { "2", "Alpha", "999" },
                                new List<string> { "2", "甲", "10" }
                            })
                    });

                ConfigExportResult result = ExcelConfigExporter.ExportAll(designDir, jsonOutDir, csOutPath);

                Assert.IsFalse(result.Success);
                Assert.IsFalse(File.Exists(csOutPath), "No C# file should be written on failure.");
                Assert.IsFalse(Directory.Exists(jsonOutDir), "No JSON directory should be created on failure.");

                string combinedErrors = string.Join("\n", result.Errors);
                StringAssert.Contains("Unit / Row 4", combinedErrors);
                StringAssert.Contains("Invalid value 'InvalidTag'", combinedErrors);
                StringAssert.Contains("Unit / Row 5", combinedErrors);
                StringAssert.Contains("id=999", combinedErrors);
                StringAssert.Contains("Unit / Row 6", combinedErrors);
                StringAssert.Contains("Duplicate id 2", combinedErrors);
            }
            finally
            {
                DeleteDirSafe(tempDir);
            }
        }

        [Test]
        public void BattleConfigLoader_LoadsPassiveTableFromResources()
        {
            Config.Clear();
            Assert.IsFalse(Config.IsLoaded);

            BattleConfigLoader.Reload();

            Assert.IsTrue(Config.IsLoaded);
            Assert.AreEqual(29, Config.Passive.List.Count);
            Assert.IsTrue(Config.Passive.TryGet(21, out PassiveConfig passive));
            Assert.AreEqual("援护阵型", passive.Name);
        }

        private sealed class SyntheticSheet
        {
            public string Name { get; }
            public List<List<string>> Rows { get; }

            public SyntheticSheet(string name, List<List<string>> rows)
            {
                Name = name;
                Rows = rows;
            }
        }

        private static void WriteSyntheticWorkbook(string filePath, List<SyntheticSheet> sheets)
        {
            XNamespace nsMain = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            XNamespace nsR = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
            XNamespace nsRel = "http://schemas.openxmlformats.org/package/2006/relationships";
            XNamespace nsCt = "http://schemas.openxmlformats.org/package/2006/content-types";

            using (FileStream fs = new FileStream(filePath, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            using (ZipArchive archive = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                XElement ctRoot = new XElement(nsCt + "Types",
                    new XElement(nsCt + "Default", new XAttribute("Extension", "rels"), new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
                    new XElement(nsCt + "Default", new XAttribute("Extension", "xml"), new XAttribute("ContentType", "application/xml")),
                    new XElement(nsCt + "Override", new XAttribute("PartName", "/xl/workbook.xml"), new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml")));

                XElement wbSheets = new XElement(nsMain + "sheets");
                XElement wbRels = new XElement(nsRel + "Relationships");

                for (int i = 0; i < sheets.Count; i++)
                {
                    int idx1 = i + 1;
                    string rId = "rId" + idx1;
                    string target = "worksheets/sheet" + idx1 + ".xml";
                    ctRoot.Add(new XElement(nsCt + "Override",
                        new XAttribute("PartName", "/xl/" + target),
                        new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml")));
                    wbSheets.Add(new XElement(nsMain + "sheet",
                        new XAttribute("name", sheets[i].Name),
                        new XAttribute("sheetId", idx1),
                        new XAttribute(nsR + "id", rId)));
                    wbRels.Add(new XElement(nsRel + "Relationship",
                        new XAttribute("Id", rId),
                        new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet"),
                        new XAttribute("Target", target)));
                }

                WriteXDoc(archive, "[Content_Types].xml", new XDocument(ctRoot));
                WriteXDoc(archive, "_rels/.rels", new XDocument(
                    new XElement(nsRel + "Relationships",
                        new XElement(nsRel + "Relationship",
                            new XAttribute("Id", "rId1"),
                            new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"),
                            new XAttribute("Target", "xl/workbook.xml")))));
                WriteXDoc(archive, "xl/workbook.xml", new XDocument(
                    new XElement(nsMain + "workbook",
                        new XAttribute(XNamespace.Xmlns + "r", nsR.NamespaceName),
                        wbSheets)));
                WriteXDoc(archive, "xl/_rels/workbook.xml.rels", new XDocument(wbRels));

                for (int s = 0; s < sheets.Count; s++)
                {
                    XElement sheetData = new XElement(nsMain + "sheetData");
                    List<List<string>> rows = sheets[s].Rows;
                    for (int r = 0; r < rows.Count; r++)
                    {
                        int rowNum = r + 1;
                        XElement rowEl = new XElement(nsMain + "row", new XAttribute("r", rowNum));
                        List<string> cols = rows[r];
                        for (int c = 0; c < cols.Count; c++)
                        {
                            string text = cols[c];
                            if (string.IsNullOrEmpty(text))
                            {
                                continue; // Intentionally test sparse cell omission!
                            }

                            string coord = OpenXmlWorkbookReader.ColumnIndexToLetters(c) + rowNum;
                            rowEl.Add(new XElement(nsMain + "c",
                                new XAttribute("r", coord),
                                new XAttribute("t", "inlineStr"),
                                new XElement(nsMain + "is", new XElement(nsMain + "t", text))));
                        }

                        sheetData.Add(rowEl);
                    }

                    WriteXDoc(archive, "xl/worksheets/sheet" + (s + 1) + ".xml",
                        new XDocument(new XElement(nsMain + "worksheet", sheetData)));
                }
            }
        }

        private static void WriteXDoc(ZipArchive archive, string entryPath, XDocument doc)
        {
            ZipArchiveEntry entry = archive.CreateEntry(entryPath);
            using (Stream stream = entry.Open())
            using (StreamWriter writer = new StreamWriter(stream, new UTF8Encoding(false)))
            {
                doc.Save(writer);
            }
        }

        private static string CreateTempDir()
        {
            string dir = Path.Combine(Path.GetTempPath(), "FE_ConfigExporterTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static void DeleteDirSafe(string dir)
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, true);
            }
        }
    }
}
