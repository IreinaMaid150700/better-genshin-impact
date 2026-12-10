using BetterGenshinImpact.GameTask.I18n;
using Newtonsoft.Json;
using System.Reflection;
using System.Text;

namespace BetterGenshinImpact.UnitTest.GameTaskTests.I18n
{
    public class GameTextServiceTests
    {
        private static readonly string Directory = Path.Combine(AppContext.BaseDirectory, "GameTask", "I18n");

        /// <summary>
        /// 已知缺项基线：改造前 resx 中就缺失的条目。补上译文后请同步从这里删除；新增缺项会导致测试失败。
        /// </summary>
        private static readonly Dictionary<string, string[]> KnownMissingKeys = new()
        {
            ["zh-Hant"] =
            [
                "Domain.MatchingChallenge",
                "Domain.QuickSetup",
                "Domain.LimitedTimeFullyOpen",
                "Domain.LimitedTimeOpen",
                "SereniteaPot.Ayuan",
                "SereniteaPot.Tubby",
                "SereniteaPot.TubbyTitle",
                "SereniteaPot.Trust",
                "SereniteaPot.RealmDepot",
            ],
            ["en"] =
            [
                "Domain.MatchingChallenge",
                "Domain.QuickSetup",
                "Domain.LimitedTimeFullyOpen",
                "Domain.LimitedTimeOpen",
                "SereniteaPot.Ayuan",
                "SereniteaPot.Tubby",
                "SereniteaPot.TubbyTitle",
                "SereniteaPot.Trust",
                "SereniteaPot.RealmDepot",
            ],
            ["fr"] =
            [
                "Domain.MatchingChallenge",
                "Domain.QuickSetup",
                "Domain.LimitedTimeFullyOpen",
                "Domain.LimitedTimeOpen",
                "SereniteaPot.Ayuan",
                "SereniteaPot.Tubby",
                "SereniteaPot.TubbyTitle",
                "SereniteaPot.Trust",
                "SereniteaPot.RealmDepot",
            ],
            ["it"] =
            [
                "Common.Use",
                "Common.Cancel",
                "Resin.Original",
                "Resin.Condensed",
                "Resin.Transient",
                "Resin.Fragile",
                "Resin.ReplenishOriginal",
                "Resin.Insufficient",
                "Domain.MatchingChallenge",
                "Domain.SinglePlayerChallenge",
                "Domain.StartChallenge",
                "Domain.RetryPrompt",
                "Domain.PetrifiedTree",
                "Map.Area.Snezhnaya",
                "Rewards.DailyCommissionRewards",
                "SereniteaPot.Ayuan",
                "SereniteaPot.Tubby",
                "SereniteaPot.TubbyTitle",
                "SereniteaPot.Trust",
                "SereniteaPot.RealmDepot",
            ],
            // 尚未在越南语客户端中核实用词的条目，核实前宁缺毋滥
            ["vi"] =
            [
                "Domain.SinglePlayerChallenge",
                "Domain.LimitedTimeFullyOpen",
                "Domain.LimitedTimeOpen",
                "Domain.MatchingChallenge",
                "Crafting.Craft",
                "SereniteaPot.Trust",
                "SereniteaPot.Tubby",
                "SereniteaPot.TubbyTitle",
            ],
        };

        /// <summary>
        /// 调用方先去掉 OCR 结果中的所有空格，再判断是否包含的条目，因此值里不能有空格
        /// </summary>
        private static readonly string[] SpaceStrippedKeys =
        [
            GameTextKeys.Domain.SinglePlayerChallenge,
            GameTextKeys.Domain.StartChallenge,
            GameTextKeys.Rewards.DailyClaimed,
            GameTextKeys.Rewards.DailyCommissionRewards,
            GameTextKeys.Fishing.Bite,
        ];

        private static GameTextService CreateSut() => new(Directory, new FakeLogger());

        private static IReadOnlyList<string> AllKeys()
        {
            var keys = new List<string>();
            Collect(typeof(GameTextKeys), keys);
            return keys;

            static void Collect(Type type, List<string> keys)
            {
                keys.AddRange(type.GetFields(BindingFlags.Public | BindingFlags.Static)
                    .Where(f => f.IsLiteral && f.FieldType == typeof(string))
                    .Select(f => (string)f.GetRawConstantValue()!));
                foreach (var nested in type.GetNestedTypes(BindingFlags.Public))
                {
                    Collect(nested, keys);
                }
            }
        }

        [Fact]
        public void GameTextKeys_ShouldBeUnique()
        {
            var keys = AllKeys();
            Assert.Equal(keys.Count, keys.Distinct().Count());
        }

        [Fact]
        public void EveryKey_ShouldExistInBaseLanguage()
        {
            var sut = CreateSut();
            var missing = AllKeys().Where(k => !sut.TryGet(k, GameTextService.BaseLanguage, out _)).ToList();
            Assert.Empty(missing);
        }

        [Theory]
        [MemberData(nameof(Languages))]
        public void JsonFile_ShouldOnlyContainRegisteredNonEmptyKeys(string language)
        {
            var json = File.ReadAllText(Path.Combine(Directory, $"{language}.json"));
            var table = JsonConvert.DeserializeObject<Dictionary<string, string>>(json);
            Assert.NotNull(table);
            Assert.Empty(table.Keys.Except(AllKeys()));
            Assert.DoesNotContain(table.Values, string.IsNullOrEmpty);
        }

        [Theory]
        [MemberData(nameof(Languages))]
        public void MissingKeys_ShouldMatchKnownBaseline(string language)
        {
            var sut = CreateSut();
            var missing = AllKeys().Where(k => !sut.TryGet(k, language, out _)).Order().ToArray();
            var expected = KnownMissingKeys.GetValueOrDefault(language, []).Order().ToArray();
            Assert.Equal(expected, missing);
        }

        /// <summary>
        /// OCR 模型只输出预组合字符，分解形式的声调符号永远匹配不上
        /// </summary>
        [Theory]
        [MemberData(nameof(Languages))]
        public void Values_ShouldBeNormalizedToFormC(string language)
        {
            var sut = CreateSut();
            var notNormalized = AllKeys().Where(k => sut.TryGet(k, language, out var value) && !value.IsNormalized(NormalizationForm.FormC));
            Assert.Empty(notNormalized);
        }

        [Theory]
        [MemberData(nameof(Languages))]
        public void SpaceStrippedValues_ShouldNotContainWhiteSpace(string language)
        {
            var sut = CreateSut();
            var withSpace = SpaceStrippedKeys.Where(k => sut.TryGet(k, language, out var value) && value.Any(char.IsWhiteSpace));
            Assert.Empty(withSpace);
        }

        /// <summary>
        /// 调用方按正则匹配的条目，样本取自越南语客户端的文本表。识别模型偶尔会丢掉空格，因此丢掉后也要匹配
        /// </summary>
        [Theory]
        [InlineData("vi", GameTextKeys.Common.Commissions, "Ủy Thác")]
        [InlineData("vi", GameTextKeys.Common.Skip, "Bỏ Qua")]
        [InlineData("vi", GameTextKeys.Common.ClickAnywhereToClose, "Nhấn vào vị trí bất kỳ để đóng", false)]
        [InlineData("vi", GameTextKeys.Common.Use, "Dùng")]
        [InlineData("vi", GameTextKeys.Common.Use, "Sử Dụng")]
        [InlineData("vi", GameTextKeys.Common.Use, "Sử dụng")]
        [InlineData("vi", GameTextKeys.Common.Cancel, "Hủy")]
        [InlineData("vi", GameTextKeys.Common.Cancel, "Huỷ")]
        [InlineData("vi", GameTextKeys.Resin.Original, "Dùng 40 Nhựa Nguyên Chất")]
        [InlineData("vi", GameTextKeys.Resin.Condensed, "Nhựa Cô Đặc")]
        [InlineData("vi", GameTextKeys.Resin.Transient, "Nhựa Khoảnh Khắc")]
        [InlineData("vi", GameTextKeys.Resin.Fragile, "Nhựa Dễ Vỡ")]
        [InlineData("vi", GameTextKeys.Resin.ReplenishOriginal, "Bổ Sung Nhựa Nguyên Chất")]
        [InlineData("vi", GameTextKeys.Resin.Insufficient, "Nhựa Nguyên Chất không đủ")]
        [InlineData("vi", GameTextKeys.Domain.ChallengeCompleted, "Hoàn Thành Khiêu Chiến")]
        [InlineData("vi", GameTextKeys.Domain.ChallengeCompleted, "Hoàn thành khiêu chiến")]
        [InlineData("vi", GameTextKeys.Domain.ChallengeCompleted, "Khiêu Chiến Thành Công!")]
        [InlineData("vi", GameTextKeys.Domain.AutoLeaving, "10s sau tự động thoát")]
        [InlineData("vi", GameTextKeys.Domain.LeyLineDisorder, "Địa Mạch Bất Thường - Ẩm Ướt", false)]
        [InlineData("vi", GameTextKeys.Domain.QuickSetup, "Lập Đội Nhanh")]
        [InlineData("vi", GameTextKeys.Domain.RetryPrompt, "Vẫn tiếp tục khiêu chiến bí cảnh này chứ?")]
        [InlineData("vi", GameTextKeys.Domain.RetryPrompt, "Vẫn tiếp tục khiêu chiến?")]
        [InlineData("vi", GameTextKeys.Domain.PetrifiedTree, "Cổ Thụ Hóa Thạch")]
        [InlineData("vi", GameTextKeys.Artifact.QuickSelect, "Chọn Nhanh")]
        [InlineData("vi", GameTextKeys.Artifact.Star1, "Thánh Di Vật 1 sao")]
        [InlineData("vi", GameTextKeys.Artifact.Star2, "Thánh Di Vật 2 sao")]
        [InlineData("vi", GameTextKeys.Artifact.Star3, "Thánh Di Vật 3 sao")]
        [InlineData("vi", GameTextKeys.Artifact.Star4, "Thánh Di Vật 4 sao")]
        [InlineData("vi", GameTextKeys.Fishing.Fish, "Câu Cá")]
        [InlineData("vi", GameTextKeys.Fishing.Fish, "Câu cá")]
        [InlineData("vi", GameTextKeys.BattlePass.OneClick, "Nhận Nhanh")]
        [InlineData("vi", GameTextKeys.BattlePass.OneClick, "Nhận Hết")]
        [InlineData("vi", GameTextKeys.BattlePass.Claim, "Nhận")]
        [InlineData("vi", GameTextKeys.Guild.Katheryne, "Katheryne")]
        [InlineData("vi", GameTextKeys.SereniteaPot.Ayuan, "Tubby")]
        public void RegexValues_ShouldMatchClientText(string language, string key, string clientText, bool matchWithoutSpaces = true)
        {
            Assert.True(CreateSut().TryGet(key, language, out var pattern));

            Assert.Matches(pattern, clientText);
            if (matchWithoutSpaces)
            {
                Assert.Matches(pattern, clientText.Replace(" ", ""));
            }
        }

        /// <summary>
        /// 主词条要求整行完全相等，样本取自越南语客户端的实机截图
        /// </summary>
        [Theory]
        [InlineData("vi", GameTextKeys.Artifact.Affix.CRITDMG, "ST Bạo Kích")]
        [InlineData("vi", GameTextKeys.Artifact.Affix.PhysicalDMGBonus, "Tăng Sát Thương Vật Lý")]
        [InlineData("vi", GameTextKeys.Artifact.Affix.ElectroDMGBonus, "Tăng ST Nguyên Tố Lôi")]
        public void ArtifactAffixes_ShouldEqualClientText(string language, string key, string clientText)
        {
            Assert.True(CreateSut().TryGet(key, language, out var value));
            Assert.Equal(clientText, value);
        }

        public static IEnumerable<object[]> Languages() => GameTextService.SupportedLanguages.Select(l => new object[] { l });

        [Theory]
        [InlineData("zh-Hans", "(挑战|达成)")]
        [InlineData("zh-Hant", "(挑戰|達成)")]
        [InlineData("en", "(Challenge|Completed)")]
        public void Get_ShouldReturnLanguageValue(string language, string expected)
        {
            Assert.Equal(expected, CreateSut().Get(GameTextKeys.Domain.ChallengeCompleted, language));
        }

        [Fact]
        public void Get_MissingInLanguage_ShouldFallbackToBaseLanguage()
        {
            Assert.Equal("快速编队", CreateSut().Get(GameTextKeys.Domain.QuickSetup, "en"));
        }

        [Theory]
        [InlineData("ja")]
        [InlineData("ru")]
        [InlineData(null)]
        public void Get_UnsupportedLanguage_ShouldUseBaseLanguage(string? language)
        {
            Assert.Equal("复苏", CreateSut().Get(GameTextKeys.Common.Revive, language));
        }

        [Fact]
        public void Get_UnregisteredKey_ShouldReturnKey()
        {
            Assert.Equal("Not.Registered", CreateSut().Get("Not.Registered", "en"));
        }

        [Fact]
        public void Get_MissingDirectory_ShouldNotThrow()
        {
            var sut = new GameTextService(Path.Combine(Directory, "not-exists"), new FakeLogger());
            Assert.Equal(GameTextKeys.Common.Revive, sut.Get(GameTextKeys.Common.Revive, "en"));
        }
    }
}
