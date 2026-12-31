using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Artemis.Core
{
    public enum StoreRowKind { Search, Featured, MostPlayed, FreeToKeep, Wishlist, WishlistSale, Specials, BestSellers, NewForYou, WishDeals, Calendar }

    public sealed class StoreGenre
    {
        public StoreGenre(string name, int tag)
        {
            LabelKey = name;
            Tag = tag;
        }

        public string Name => Words.English(LabelKey);
        internal string LabelKey { get; }

        public int Tag { get; }
    }

    public sealed class StoreRow
    {
        public string Key { get; set; }
        public string Title { get; set; }
        public StoreRowKind Kind { get; set; }
        public string Query { get; set; }
        public Func<StoreGame, bool> Keep { get; set; }
        // A title that needs the row's games, such as a price written the way Steam writes this currency.
        public Func<IReadOnlyList<StoreGame>, string> TitleFromGames { get; set; }
        public bool IsGenre { get; set; }
        public List<StoreGame> Games { get; } = new List<StoreGame>();
        public int NextPage { get; set; }
        public bool More { get; set; }
        public bool Loaded { get; set; }
        public bool Failed { get; set; }
        internal DateTime? OfflineSince { get; set; }

        public bool Pages => Kind == StoreRowKind.Search || Kind == StoreRowKind.MostPlayed;
    }

    public static class StoreTabs
    {
        public const string Featured = "Featured";
        public const string Specials = "Specials";
        public const string BestSellers = "Best sellers";
        public const string NewForYou = "New for you";
        public const string ComingUp = "Coming up";
        public const string TopAndNew = "Top & new";
        public const string Wishlist = "Wishlist";

        // Deals and Top & new keep their rows below; the offers page took their place among the tabs.
        public static readonly string[] All = { Specials, BestSellers, NewForYou, Featured, ComingUp };

        // Tabs shown as the offers page; the others are rows of covers.
        public static bool IsBento(string tab) => All.Contains(tab);

        // Steam's tag ids (store.steampowered.com/tagdata/populartags).
        public static readonly StoreGenre[] Genres =
        {
            new StoreGenre("ArtemisCoreTextAction", 19), new StoreGenre("ArtemisCoreTextAdventure", 21), new StoreGenre("ArtemisCoreTextRPG", 122), new StoreGenre("ArtemisCoreTextStrategy", 9),
            new StoreGenre("ArtemisCoreTextSimulation", 599), new StoreGenre("ArtemisCoreTextShooter", 1774), new StoreGenre("ArtemisCoreTextOpenWorld", 1695), new StoreGenre("ArtemisCoreTextSurvival", 1662),
            new StoreGenre("ArtemisCoreTextHorror", 1667), new StoreGenre("ArtemisCoreTextStoryRich", 1742), new StoreGenre("ArtemisCoreTextCoOp", 1685), new StoreGenre("ArtemisCoreTextRoguelike", 1716),
            new StoreGenre("ArtemisCoreTextSoulsLike", 29482), new StoreGenre("ArtemisCoreTextMetroidvania", 1628), new StoreGenre("ArtemisCoreTextPlatformer", 1625), new StoreGenre("ArtemisCoreTextPuzzle", 1664),
            new StoreGenre("ArtemisCoreTextRacing", 699), new StoreGenre("ArtemisCoreTextSports", 701), new StoreGenre("ArtemisCoreTextFighting", 1743), new StoreGenre("ArtemisCoreTextCityBuilder", 4328),
            new StoreGenre("ArtemisCoreTextCozy", 97376), new StoreGenre("ArtemisCoreTextIndie", 492)
        };

        public static string Label(string tab)
        {
            var offers = StoreBentoText.Tab(tab);
            if (offers != null) return offers;
            switch (tab)
            {
                case "Deals": return Words.Say("ArtemisCoreTextDeals");
                case TopAndNew: return Words.Say("ArtemisCoreTextTopNew");
                case "Genres": return Words.Say("ArtemisCoreTextGenres");
                case "Free": return Words.Say("ArtemisCoreTextFree");
                case Wishlist: return Words.Say("ArtemisCoreTextWishlist");
                default: return tab;
            }
        }

        public static IReadOnlyList<string> Offered(bool signedIn) => signedIn ? All : All.Where(t => t != Wishlist).ToArray();

        public static List<StoreRow> Rows(string tab, IReadOnlyList<StoreGenre> forYou, StoreCurrency currency)
        {
            switch (tab)
            {
                case Specials:
                    return new List<StoreRow> { Shelf("specials", StoreRowKind.Specials) };
                case BestSellers:
                    return new List<StoreRow> { Shelf("bestsellers", StoreRowKind.BestSellers) };
                case NewForYou:
                    return new List<StoreRow> { Shelf("newforyou", StoreRowKind.NewForYou) };
                case Featured:
                    return new List<StoreRow> { Shelf("wishdeals", StoreRowKind.WishDeals) };
                case ComingUp:
                    return new List<StoreRow> { Shelf("calendar", StoreRowKind.Calendar) };
                case "Deals":
                    return new List<StoreRow>
                    {
                        OnSale(),
                        Search("deep", "ArtemisCoreTextDeepDiscounts", "specials=1", g => g.Discount >= 75),
                        Search("salereviews", "ArtemisCoreTextBestReviewedOnSale", "specials=1", g => g.ReviewPercent >= 90 && g.Reviews >= 2000),
                        Cheap(currency)
                    };
                case TopAndNew:
                    return new List<StoreRow> { TopSellers(), MostPlayed(), TopRated(), NewReleases(), Upcoming() };
                case "Genres":
                    return Genres.Select(g => Genre(g, Words.Say(g.LabelKey), "tag:")).ToList();
                case "Free":
                    return new List<StoreRow> { Special("freekeep", "ArtemisCoreTextFreeToKeep", StoreRowKind.FreeToKeep), FreeToPlay() };
                case Wishlist:
                    return new List<StoreRow> { Special("wishsale", "ArtemisCoreTextYourWishlistOnSale", StoreRowKind.WishlistSale), Special("wish", "ArtemisCoreTextYourWishlist", StoreRowKind.Wishlist) };
                default:
                    return new List<StoreRow>();
            }
        }

        private static StoreRow Shelf(string key, StoreRowKind kind) => new StoreRow { Key = key, Title = StoreBentoText.Tab(TabOf(kind)), Kind = kind };

        private static string TabOf(StoreRowKind kind) => kind == StoreRowKind.Specials ? Specials : kind == StoreRowKind.BestSellers ? BestSellers
            : kind == StoreRowKind.NewForYou ? NewForYou : kind == StoreRowKind.Calendar ? ComingUp : Featured;

        // "Under C$ 13": the amount takes the symbol and marks of a price Steam gave this row, else "13 CAD".
        private static StoreRow Cheap(StoreCurrency currency)
        {
            var row = Search("cheap", Words.Say("ArtemisCoreTextUnder0", currency.Cheap), "specials=1",
                g => g.PriceCents > 0 && g.PriceCents <= currency.CheapCents, false);
            row.TitleFromGames = games => Words.Say("ArtemisCoreTextUnder0",
                currency.CheapLike(games.FirstOrDefault(g => g.PriceCents > 0 && !string.IsNullOrEmpty(g.Price))?.Price));
            return row;
        }

        private static StoreRow OnSale() => Search("sale", "ArtemisCoreTextOnSale", "specials=1");
        private static StoreRow TopSellers() => Search("top", "ArtemisCoreTextTopSellers", "filter=topsellers");
        private static StoreRow TopRated() => Search("toprated", "ArtemisCoreTextTopRated", "filter=topsellers", g => g.ReviewPercent >= 90 && g.Reviews >= 5000);
        private static StoreRow NewReleases() => Search("new", "ArtemisCoreTextNewReleases", "filter=popularnew&sort_by=Released_DESC");
        private static StoreRow Upcoming() => Search("soon", "ArtemisCoreTextPopularUpcoming", "filter=popularcomingsoon");
        private static StoreRow FreeToPlay() => Search("f2p", "ArtemisCoreTextFreeToPlay", "tags=113");
        private static StoreRow MostPlayed() => Special("mostplayed", "ArtemisCoreTextMostPlayed", StoreRowKind.MostPlayed);

        private static StoreRow Genre(StoreGenre genre, string title, string prefix) =>
            new StoreRow { Key = prefix + genre.Tag, Title = title, Kind = StoreRowKind.Search, Query = "filter=topsellers&tags=" + genre.Tag, IsGenre = true };

        private static StoreRow Search(string key, string title, string query, Func<StoreGame, bool> keep = null, bool translate = true) =>
            new StoreRow { Key = key, Title = translate ? Words.Say(title) : title, Kind = StoreRowKind.Search, Query = query, Keep = keep };

        private static StoreRow Special(string key, string title, StoreRowKind kind) => new StoreRow { Key = key, Title = Words.Say(title), Kind = kind };
    }

    // The genres the player plays most, worked out on the PC: each game adds its playtime in hours plus one to each of
    // its genres Steam has a tag for. Indie and Casual say too little about a player to suggest from.
    public static class StoreForYou
    {
        private static readonly string[][] GenreWords =
        {
            new[] { "role-playing", "RPG" }, new[] { "rpg", "RPG" }, new[] { "souls", "Souls-like" }, new[] { "metroidvania", "Metroidvania" },
            new[] { "roguelike", "Roguelike" }, new[] { "roguelite", "Roguelike" }, new[] { "shooter", "Shooter" }, new[] { "fps", "Shooter" },
            new[] { "strateg", "Strategy" }, new[] { "tactic", "Strategy" }, new[] { "simulat", "Simulation" }, new[] { "racing", "Racing" },
            new[] { "driving", "Racing" }, new[] { "sport", "Sports" }, new[] { "puzzle", "Puzzle" }, new[] { "platform", "Platformer" },
            new[] { "fighting", "Fighting" }, new[] { "beat 'em up", "Fighting" }, new[] { "horror", "Horror" }, new[] { "survival", "Survival" },
            new[] { "open world", "Open world" }, new[] { "city", "City builder" }, new[] { "adventure", "Adventure" }, new[] { "action", "Action" }
        };

        public static StoreGenre Match(string genre)
        {
            var name = (genre ?? "").ToLowerInvariant();
            var hit = GenreWords.FirstOrDefault(w => name.Contains(w[0]));
            return hit == null ? null : StoreTabs.Genres.First(g => g.Name == hit[1]);
        }

        public static List<StoreGenre> Pick(IEnumerable<KeyValuePair<IEnumerable<string>, ulong>> games, int count = 3)
        {
            var score = new Dictionary<StoreGenre, double>();
            foreach (var game in games)
            {
                foreach (var genre in (game.Key ?? Enumerable.Empty<string>()).Select(Match).Where(g => g != null).Distinct())
                {
                    score.TryGetValue(genre, out var total);
                    score[genre] = total + game.Value / 3600.0 + 1;
                }
            }

            return score.OrderByDescending(p => p.Value).ThenBy(p => Array.IndexOf(StoreTabs.Genres, p.Key)).Select(p => p.Key).Take(count).ToList();
        }
    }

    public sealed class StoreCatalog
    {
        private const int Enough = 10;
        private const int MostPages = 4;

        private readonly StoreClient client;
        private readonly Func<string> country;
        private readonly Func<StoreGame, bool> owned;
        private readonly Func<Task<List<int>>> wishlist;

        public StoreCatalog(StoreClient client, Func<string> country, Func<StoreGame, bool> owned, Func<Task<List<int>>> wishlist,
            Func<IReadOnlyList<StoreSeed>> seeds = null)
        {
            this.seeds = seeds ?? (() => new StoreSeed[0]);
            this.client = client;
            this.country = country;
            this.owned = owned;
            this.wishlist = wishlist;
        }

        private readonly Func<IReadOnlyList<StoreSeed>> seeds;

        public async Task<bool> Load(StoreRow row)
        {
            row.Games.Clear();
            row.NextPage = 0;
            row.More = false;
            row.Failed = false;
            List<StoreGame> games;
            switch (row.Kind)
            {
                case StoreRowKind.Search:
                case StoreRowKind.MostPlayed:
                    var added = await More(row).ConfigureAwait(false);
                    row.Loaded = added >= 0;
                    row.Failed = added < 0;
                    return row.Loaded;
                case StoreRowKind.Specials:
                    games = Paid(await ById(await client.FrontIds("specials", country()).ConfigureAwait(false)).ConfigureAwait(false));
                    break;
                case StoreRowKind.BestSellers:
                    // Steam's front list is about ten games, some free or not games: the top sellers search fills it up to 30.
                    var front = await client.FrontIds("top_sellers", country()).ConfigureAwait(false);
                    var sellers = front?.ToList() ?? new List<int>();
                    var answered = front != null;
                    for (var next = 0; next < 2; next++)
                    {
                        var found = await client.Search("filter=topsellers", next, country()).ConfigureAwait(false);
                        if (found == null) break;
                        answered = true;
                        sellers.AddRange(found.Games.Where(g => !g.IsFree).Select(g => g.AppId));
                        if (!found.More) break;
                    }

                    games = answered ? Paid(await ById(sellers.Distinct().Take(60).ToList()).ConfigureAwait(false))?.Take(30).ToList() : null;
                    break;
                case StoreRowKind.NewForYou:
                    games = Paid(await ById(await NewIds().ConfigureAwait(false)).ConfigureAwait(false));
                    break;
                case StoreRowKind.WishDeals:
                    var wished = wishlist == null ? null : await wishlist().ConfigureAwait(false);
                    games = wished == null ? new List<StoreGame>()
                        : Paid(await ById(wished.Take(300).ToList()).ConfigureAwait(false))?.Where(g => g.Discount > 0 && !owned(g)).ToList();
                    break;
                case StoreRowKind.Calendar:
                    games = await CalendarGames().ConfigureAwait(false);
                    break;
                case StoreRowKind.Featured:
                    games = await ById(await client.FeaturedIds(country()).ConfigureAwait(false)).ConfigureAwait(false);
                    break;
                case StoreRowKind.FreeToKeep:
                    games = (await ById(await client.FreeToKeepIds().ConfigureAwait(false)).ConfigureAwait(false))?.Where(g => g.FreeToKeep).ToList();
                    break;
                default:
                    var ids = wishlist == null ? null : await wishlist().ConfigureAwait(false);
                    games = (await ById(ids?.Take(300).ToList()).ConfigureAwait(false))?.Where(g => !owned(g)).ToList();
                    if (games != null && row.Kind == StoreRowKind.WishlistSale) games = games.Where(g => g.Discount > 0).OrderByDescending(g => g.Discount).ToList();
                    break;
            }

            row.Failed = games == null;
            row.Loaded = !row.Failed;
            if (games != null) row.Games.AddRange(games);
            return row.Loaded;
        }

        // The row's next games at its end (filtered rows read on until they have some), or -1 when Steam can't be
        // reached.
        public async Task<int> More(StoreRow row)
        {
            if (row.NextPage > 0 && !row.More) return 0;
            var added = 0;
            var pages = 0;
            do
            {
                StorePageResult page;
                if (row.Kind == StoreRowKind.MostPlayed) page = await MostPlayedPage(row.NextPage).ConfigureAwait(false);
                else page = await client.Search(row.Query, row.NextPage, country()).ConfigureAwait(false);
                if (page == null) return added > 0 ? added : -1;
                row.NextPage++;
                row.More = page.More;
                var seen = new HashSet<int>(row.Games.Select(g => g.AppId));
                var fresh = page.Games.Where(g => seen.Add(g.AppId) && (row.Keep == null || row.Keep(g))).ToList();
                row.Games.AddRange(fresh);
                added += fresh.Count;
                pages++;
            } while (row.Keep != null && row.More && added < Enough && pages < MostPages);

            return added;
        }

        private static List<StoreGame> Paid(List<StoreGame> games) => games?.Where(g => !g.IsFree).ToList();

        private bool OwnsId(int id) => seeds().Any(s => s.AppId == id);

        // The tags of what is played most.
        private async Task<List<int>> Profile()
        {
            var played = StoreShelves.Seeds(seeds(), 15);
            if (played.Count == 0) return new List<int>();
            var items = await client.Items(played.Select(s => s.AppId).ToList(), country()).ConfigureAwait(false);
            if (items == null) return new List<int>();
            var tags = items.Where(g => g.Tags != null).ToDictionary(g => g.AppId, g => (IReadOnlyList<int>)g.Tags);
            return StoreShelves.Profile(played, tags, DateTime.Now);
        }

        private async Task<List<int>> ByProfile(string filter, IReadOnlyList<int> profile)
        {
            var lists = new List<IReadOnlyList<int>>();
            foreach (var tags in StoreShelves.TagPairs(profile))
            {
                var page = await client.Search("filter=" + filter + "&tags=" + tags, 0, country()).ConfigureAwait(false);
                if (page != null) lists.Add(page.Games.Select(g => g.AppId).ToList());
            }

            return StoreShelves.Mix(lists, OwnsId);
        }

        private async Task<List<int>> Likes()
        {
            var lists = new List<IReadOnlyList<int>>();
            foreach (var seed in StoreShelves.Seeds(seeds(), 4))
                lists.Add(await client.LikeIds(seed.AppId, country()).ConfigureAwait(false));
            return StoreShelves.Mix(lists, OwnsId);
        }

        // New releases by what is played: "more like this" first, then the popular new games of its tags.
        private async Task<List<int>> NewIds()
        {
            var likes = await Likes().ConfigureAwait(false);
            var tagged = await ByProfile("popularnew", await Profile().ConfigureAwait(false)).ConfigureAwait(false);
            var ids = likes.Concat(tagged).Distinct().Take(StoreShelves.Most).ToList();
            if (ids.Count > 0) return ids;
            return (await client.Search("filter=popularnew", 0, country()).ConfigureAwait(false))?.Games.Select(g => g.AppId).ToList();
        }

        private async Task<List<StoreGame>> CalendarGames()
        {
            var wished = (wishlist == null ? null : await wishlist().ConfigureAwait(false)) ?? new List<int>();
            var soon = await ByProfile("popularcomingsoon", await Profile().ConfigureAwait(false)).ConfigureAwait(false);
            if (soon.Count == 0)
                soon = (await client.Search("filter=popularcomingsoon", 0, country()).ConfigureAwait(false))?.Games.Select(g => g.AppId).ToList() ?? new List<int>();
            var games = await ById(wished.Take(300).Concat(soon).Concat(await Likes().ConfigureAwait(false)).Distinct().ToList()).ConfigureAwait(false);
            return games == null ? null : StoreShelves.Calendar(games.Where(g => !owned(g)), DateTime.Now);
        }

        private List<int> mostPlayed;

        private async Task<StorePageResult> MostPlayedPage(int page)
        {
            if (page == 0 || mostPlayed == null) mostPlayed = await client.MostPlayedIds().ConfigureAwait(false);
            if (mostPlayed == null) return null;
            var ids = mostPlayed.Skip(page * StoreClient.PageSize).Take(StoreClient.PageSize).ToList();
            var games = ids.Count == 0 ? new List<StoreGame>() : await client.Items(ids, country()).ConfigureAwait(false);
            return games == null ? null : new StorePageResult(games, (page + 1) * StoreClient.PageSize < mostPlayed.Count);
        }

        private async Task<List<StoreGame>> ById(List<int> ids)
        {
            if (ids == null) return null;
            return ids.Count == 0 ? new List<StoreGame>() : await client.Items(ids, country()).ConfigureAwait(false);
        }
    }

    public sealed class StoreCurrency
    {
        public StoreCurrency(string country, string countryName, string code, string currencyName, long cheapCents)
        {
            Country = country;
            countryNameKey = countryName;
            Code = code;
            currencyNameKey = currencyName;
            CheapCents = cheapCents;
        }

        public string Country { get; }
        private readonly string countryNameKey;
        private readonly string currencyNameKey;

        public string CountryName => Words.English(countryNameKey);
        public string Code { get; }
        public string CurrencyName => Words.English(currencyNameKey);
        public long CheapCents { get; }

        public string Label => Words.Say(countryNameKey) + " · " + Words.Say(currencyNameKey);

        public string Cheap => (CheapCents / 100m).ToString("0.##", Words.Culture) + " " + Code;

        public string CheapLike(string steamPrice) =>
            (steamPrice == null ? null : StorePriceView.LikeSteamWhole(CheapCents / 100m, steamPrice)) ?? Cheap;
    }

    // Steam's price regions. "Under a price" is about ten US dollars in each currency.
    public static class StoreCurrencies
    {
        public static readonly StoreCurrency[] All =
        {
            C("US", "ArtemisCoreTextUnitedStates", "USD", "ArtemisCoreTextUSDollar", 1000), C("CA", "ArtemisCoreTextCanada", "CAD", "ArtemisCoreTextCanadianDollar", 1300),
            C("GB", "ArtemisCoreTextUnitedKingdom", "GBP", "ArtemisCoreTextBritishPound", 900), C("FR", "ArtemisCoreTextFrance", "EUR", "ArtemisCoreTextEuro", 1000), C("DE", "ArtemisCoreTextGermany", "EUR", "ArtemisCoreTextEuro", 1000),
            C("ES", "ArtemisCoreTextSpain", "EUR", "ArtemisCoreTextEuro", 1000), C("IT", "ArtemisCoreTextItaly", "EUR", "ArtemisCoreTextEuro", 1000), C("NL", "ArtemisCoreTextNetherlands", "EUR", "ArtemisCoreTextEuro", 1000),
            C("BE", "ArtemisCoreTextBelgium", "EUR", "ArtemisCoreTextEuro", 1000), C("AT", "ArtemisCoreTextAustria", "EUR", "ArtemisCoreTextEuro", 1000), C("PT", "ArtemisCoreTextPortugal", "EUR", "ArtemisCoreTextEuro", 1000),
            C("IE", "ArtemisCoreTextIreland", "EUR", "ArtemisCoreTextEuro", 1000), C("FI", "ArtemisCoreTextFinland", "EUR", "ArtemisCoreTextEuro", 1000), C("PL", "ArtemisCoreTextPoland", "PLN", "ArtemisCoreTextPolishZOty", 4000),
            C("CH", "ArtemisCoreTextSwitzerland", "CHF", "ArtemisCoreTextSwissFranc", 900), C("NO", "ArtemisCoreTextNorway", "NOK", "ArtemisCoreTextNorwegianKrone", 11000),
            C("UA", "ArtemisCoreTextUkraine", "UAH", "ArtemisCoreTextUkrainianHryvnia", 40000), C("KZ", "ArtemisCoreTextKazakhstan", "KZT", "ArtemisCoreTextKazakhstaniTenge", 500000),
            C("AU", "ArtemisCoreTextAustralia", "AUD", "ArtemisCoreTextAustralianDollar", 1500), C("NZ", "ArtemisCoreTextNewZealand", "NZD", "ArtemisCoreTextNewZealandDollar", 1600),
            C("JP", "ArtemisCoreTextJapan", "JPY", "ArtemisCoreTextJapaneseYen", 150000), C("KR", "ArtemisCoreTextSouthKorea", "KRW", "ArtemisCoreTextSouthKoreanWon", 1300000),
            C("CN", "ArtemisCoreTextChina", "CNY", "ArtemisCoreTextChineseYuan", 7000), C("HK", "ArtemisCoreTextHongKong", "HKD", "ArtemisCoreTextHongKongDollar", 7800),
            C("TW", "ArtemisCoreTextTaiwan", "TWD", "ArtemisCoreTextNewTaiwanDollar", 32000), C("SG", "ArtemisCoreTextSingapore", "SGD", "ArtemisCoreTextSingaporeDollar", 1300),
            C("MY", "ArtemisCoreTextMalaysia", "MYR", "ArtemisCoreTextMalaysianRinggit", 4500), C("TH", "ArtemisCoreTextThailand", "THB", "ArtemisCoreTextThaiBaht", 35000),
            C("ID", "ArtemisCoreTextIndonesia", "IDR", "ArtemisCoreTextIndonesianRupiah", 15000000), C("PH", "ArtemisCoreTextPhilippines", "PHP", "ArtemisCoreTextPhilippinePeso", 50000),
            C("VN", "ArtemisCoreTextVietnam", "VND", "ArtemisCoreTextVietnameseDong", 25000000), C("IN", "ArtemisCoreTextIndia", "INR", "ArtemisCoreTextIndianRupee", 80000),
            C("SA", "ArtemisCoreTextSaudiArabia", "SAR", "ArtemisCoreTextSaudiRiyal", 3700), C("AE", "ArtemisCoreTextUnitedArabEmirates", "AED", "ArtemisCoreTextUAEDirham", 3700),
            C("QA", "ArtemisCoreTextQatar", "QAR", "ArtemisCoreTextQatariRiyal", 3600), C("KW", "ArtemisCoreTextKuwait", "KWD", "ArtemisCoreTextKuwaitiDinar", 300),
            C("IL", "ArtemisCoreTextIsrael", "ILS", "ArtemisCoreTextIsraeliShekel", 3700), C("ZA", "ArtemisCoreTextSouthAfrica", "ZAR", "ArtemisCoreTextSouthAfricanRand", 18000),
            C("BR", "ArtemisCoreTextBrazil", "BRL", "ArtemisCoreTextBrazilianReal", 5000), C("MX", "ArtemisCoreTextMexico", "MXN", "ArtemisCoreTextMexicanPeso", 18000),
            C("CL", "ArtemisCoreTextChile", "CLP", "ArtemisCoreTextChileanPeso", 950000), C("CO", "ArtemisCoreTextColombia", "COP", "ArtemisCoreTextColombianPeso", 4000000),
            C("PE", "ArtemisCoreTextPeru", "PEN", "ArtemisCoreTextPeruvianSol", 3700)
        };

        public static StoreCurrency For(string chosen, string region)
        {
            return Find(chosen) ?? Find(region) ?? All[0];
        }

        public static string WindowsRegion()
        {
            try
            {
                return RegionInfo.CurrentRegion.TwoLetterISORegionName;
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        private static StoreCurrency Find(string country) =>
            string.IsNullOrEmpty(country) ? null : All.FirstOrDefault(c => string.Equals(c.Country, country, StringComparison.OrdinalIgnoreCase));

        private static StoreCurrency C(string country, string countryName, string code, string currencyName, long cheapCents) =>
            new StoreCurrency(country, countryName, code, currencyName, cheapCents);
    }

    // Which store games are already in the Playnite library: a Steam game by its app id, any game by its name.
    public sealed class StoreOwned
    {
        private readonly Dictionary<int, Guid> bySteamId = new Dictionary<int, Guid>();
        private readonly Dictionary<string, Guid> byName = new Dictionary<string, Guid>();

        public void Add(Guid id, int steamAppId, string name)
        {
            if (steamAppId > 0 && !bySteamId.ContainsKey(steamAppId)) bySteamId[steamAppId] = id;
            var key = Key(name);
            if (key.Length > 0 && !byName.ContainsKey(key)) byName[key] = id;
        }

        public Guid? Find(StoreGame game)
        {
            if (game == null) return null;
            if (bySteamId.TryGetValue(game.AppId, out var id)) return id;
            return byName.TryGetValue(Key(game.Name), out id) ? id : (Guid?)null;
        }

        public bool Has(StoreGame game) => Find(game) != null;

        public static string Key(string name)
        {
            var key = new StringBuilder();
            foreach (var c in (name ?? "").ToLowerInvariant())
            {
                if (char.IsLetterOrDigit(c)) key.Append(c);
            }

            return key.ToString();
        }
    }
}
