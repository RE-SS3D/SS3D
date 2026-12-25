#if UNITY_EDITOR
namespace SS3D.Systems.Substances.Editor
{
    /// <summary>
    /// The bar's drinks and cocktails (chemistry.md §4a), for <see cref="ReagentRegistryGenerator"/>. The dispensers' lists, the
    /// strengths, colours and recipes are /tg/'s: <c>chem_dispenser.dm</c> (<c>drinks</c>, <c>drinks/beer</c>),
    /// <c>alcohol_reagents.dm</c> (<c>boozepwr</c>) and <c>recipes/drinks/</c>, every mix the two dispensers' taps can make.
    /// Drinks /tg/ colours for their sprite but are clear in a glass (vodka, tonic, soda water) are clear here. The Gargle
    /// Blaster has no strength in /tg/, which scripts its effects instead: here it is a very strong drink.
    /// </summary>
    public static class DrinkSeeds
    {
        public readonly struct Drink
        {
            public readonly string Id;
            public readonly string DisplayName;
            public readonly string Colour;
            public readonly float Opacity;

            /// <summary>/tg/'s boozepwr: 0 for a soft drink, 75 for whiskey.</summary>
            public readonly float AlcoholStrength;

            public Drink(string id, string displayName, string colour, float opacity, float alcoholStrength)
            {
                Id = id;
                DisplayName = displayName;
                Colour = colour;
                Opacity = opacity;
                AlcoholStrength = alcoholStrength;
            }
        }

        public readonly struct Mix
        {
            public readonly string Makes;
            public readonly (string Id, float Parts)[] From;

            public Mix(string makes, params (string Id, float Parts)[] from)
            {
                Makes = makes;
                From = from;
            }
        }

        /// <summary>/tg/'s <c>beer_dispensable_reagents</c>.</summary>
        public static readonly string[] BoozeTaps =
        {
            "absinthe", "ale", "applejack", "beer", "coconut_rum", "cognac",
            "creme_de_cacao", "creme_de_coconut", "creme_de_menthe", "curacao", "gin", "hard_cider",
            "kahlua", "malt_liquor", "navy_rum", "rice_beer", "rum", "sake",
            "tequila", "triple_sec", "vermouth", "vodka", "whiskey", "wine",
            "yuyake",
        };

        /// <summary>/tg/'s <c>drinks_dispensable_reagents</c>.</summary>
        public static readonly string[] SodaTaps =
        {
            "coffee", "space_cola", "cream", "dr_gibb", "grenadine", "ice",
            "iced_tea", "lemon_juice", "lemon_lime", "lime_juice", "melon_soda", "menthol",
            "orange_juice", "pineapple_juice", "pwr_game", "shamblers_juice", "space_mountain_wind", "soda_water",
            "sol_dry", "space_up", "sugar", "tea", "tomato_juice", "tonic_water",
            "water",
        };

        public static readonly Drink[] Drinks =
        {
            // Booze.
            new("absinthe", "Absinthe", "#0ace00", 0.9f, 80f),
            new("ale", "Ale", "#976063", 0.9f, 65f),
            new("applejack", "Applejack", "#ff6633", 0.9f, 20f),
            new("beer", "Beer", "#d7bc31", 0.9f, 25f),
            new("coconut_rum", "Coconut Rum", "#e4f2f5", 0.4f, 21f),
            new("cognac", "Cognac", "#ab3c05", 0.9f, 75f),
            new("creme_de_cacao", "Creme de Cacao", "#350900", 0.9f, 20f),
            new("creme_de_coconut", "Creme de Coconut", "#f7f0d0", 0.9f, 20f),
            new("creme_de_menthe", "Creme de Menthe", "#467446", 0.9f, 20f),
            new("curacao", "Curacao", "#1a5fa1", 0.9f, 30f),
            new("gin", "Gin", "#d8e8f0", 0.4f, 45f),
            new("hard_cider", "Hard Cider", "#cd6839", 0.9f, 25f),
            new("kahlua", "Kahlua", "#8e8368", 0.9f, 45f),
            new("malt_liquor", "Malt Liquor", "#d7bc31", 0.9f, 35f),
            new("navy_rum", "Navy Rum", "#d8e8f0", 0.9f, 90f),
            new("rice_beer", "Rice Beer", "#664300", 0.9f, 5f),
            new("rum", "Rum", "#c9c07e", 0.9f, 60f),
            new("sake", "Sake", "#dddddd", 0.4f, 70f),
            new("tequila", "Tequila", "#ffff91", 0.9f, 70f),
            new("triple_sec", "Triple Sec", "#ffcc66", 0.9f, 30f),
            new("vermouth", "Vermouth", "#91ff91", 0.9f, 45f),
            new("vodka", "Vodka", "#e6eef2", 0.35f, 65f),
            new("whiskey", "Whiskey", "#b4a287", 0.9f, 75f),
            new("wine", "Wine", "#7e4043", 0.9f, 35f),
            new("yuyake", "Yuyake", "#f54040", 0.9f, 40f),
            // Only in its own bottle: SS3D's own, a darker wine of the same strength.
            new("french_wine", "French Wine", "#5b1a24", 0.9f, 35f),
            // Soft drinks and mixers; water and Space Cola are core reagents.
            new("coffee", "Coffee", "#482000", 0.9f, 0f),
            new("cream", "Cream", "#dfd7af", 0.9f, 0f),
            new("dr_gibb", "Dr. Gibb", "#102000", 0.9f, 0f),
            new("grenadine", "Grenadine", "#ea1d26", 0.9f, 0f),
            new("ice", "Ice", "#cfe6ee", 0.35f, 0f),
            new("iced_tea", "Iced Tea", "#104038", 0.9f, 0f),
            new("lemon_juice", "Lemon Juice", "#ebeb9e", 0.9f, 0f),
            new("lemon_lime", "Lemon Lime", "#8cff00", 0.9f, 0f),
            new("lime_juice", "Lime Juice", "#a6f19a", 0.9f, 0f),
            new("melon_soda", "Melon Soda", "#6feb48", 0.9f, 0f),
            new("menthol", "Menthol", "#80af9c", 0.9f, 0f),
            new("orange_juice", "Orange Juice", "#e78108", 0.9f, 0f),
            new("pineapple_juice", "Pineapple Juice", "#f7d435", 0.9f, 0f),
            new("pwr_game", "Pwr Game", "#9385bf", 0.9f, 0f),
            new("shamblers_juice", "Shambler's Juice", "#f00060", 0.9f, 0f),
            new("space_mountain_wind", "Space Mountain Wind", "#102000", 0.9f, 0f),
            new("soda_water", "Soda Water", "#dce8ea", 0.35f, 0f),
            new("sol_dry", "Sol Dry", "#f7d26a", 0.9f, 0f),
            new("space_up", "Space-Up", "#00ff00", 0.9f, 0f),
            new("sugar", "Sugar", "#ffffff", 0.9f, 0f),
            new("tea", "Tea", "#101000", 0.9f, 0f),
            new("tomato_juice", "Tomato Juice", "#731008", 0.9f, 0f),
            new("tonic_water", "Tonic Water", "#dcebf0", 0.35f, 0f),
            // Only in a cup from the Hot Drinks vendor. /tg/'s latte is a bright orange; this is the brown of the cup's own art.
            new("cafe_latte", "Caffe Latte", "#995c30", 0.9f, 0f),
            new("hot_coco", "Hot Cocoa", "#3b240e", 0.9f, 0f),
            // Only in a can: /tg/'s laughter, and SS3D's own soda. Neither dispenser pours them.
            new("laughter", "Laughter", "#ff4dd2", 0.9f, 0f),
            new("beeps_soda", "Beep's Soda", "#b5651d", 0.9f, 0f),
            // Cocktails.
            new("gin_and_tonic", "Gin and Tonic", "#cae7ec", 0.4f, 20f),
            new("rum_and_coke", "Rum and Coke", "#3e1b00", 0.9f, 30f),
            new("martini", "Classic Martini", "#cddbac", 0.9f, 60f),
            new("vodka_martini", "Vodka Martini", "#cddcad", 0.9f, 65f),
            new("whiskey_cola", "Whiskey Cola", "#3e1b00", 0.9f, 40f),
            new("screwdriver", "Screwdriver", "#a68310", 0.9f, 40f),
            new("bloody_mary", "Bloody Mary", "#bf707c", 0.9f, 55f),
            new("gargle_blaster", "Pan-Galactic Gargle Blaster", "#9cc8b4", 0.9f, 90f),
            new("brave_bull", "Brave Bull", "#a79f98", 0.9f, 60f),
            new("tequila_sunrise", "Tequila Sunrise", "#ffe48c", 0.9f, 45f),
            new("irish_cream", "Irish Cream", "#e3d0b2", 0.9f, 35f),
            new("margarita", "Margarita", "#8cff8c", 0.9f, 35f),
            new("whiskey_soda", "Whiskey Soda", "#ffcc33", 0.9f, 40f),
            new("black_russian", "Black Russian", "#360000", 0.9f, 60f),
            new("manhattan", "Manhattan", "#ff3300", 0.9f, 50f),
            new("vodka_and_tonic", "Vodka and Tonic", "#dfeaee", 0.35f, 40f),
            new("gin_fizz", "Gin Fizz", "#ffffcc", 0.9f, 25f),
            new("bahama_mama", "Bahama Mama", "#ff7f3b", 0.9f, 35f),
            new("antifreeze", "Anti-freeze", "#30f0f8", 0.9f, 35f),
            new("moscow_mule", "Moscow Mule", "#eef1aa", 0.9f, 30f),
            new("painkiller", "Painkiller", "#ead677", 0.9f, 20f),
            new("pina_colada", "Pina Colada", "#fff1b2", 0.9f, 40f),
            new("iced_beer", "Iced Beer", "#664300", 0.9f, 15f),
            new("grog", "Grog", "#e0e058", 0.9f, 1f),
            new("andalusia", "Andalusia", "#c8f860", 0.9f, 45f),
            new("snow_white", "Snow White", "#ffffff", 0.9f, 20f),
            new("thirteen_loko", "Thirteen Loko", "#102000", 0.9f, 80f),
            new("whiskey_sour", "Whiskey Sour", "#ffc931", 0.9f, 35f),
            new("grasshopper", "Grasshopper", "#00ff00", 0.9f, 15f),
            new("stinger", "Stinger", "#ccff99", 0.9f, 55f),
            new("sugar_rush", "Sugar Rush", "#ff226c", 0.9f, 10f),
            new("alexander", "Alexander", "#f5e9d3", 0.9f, 50f),
            new("sidecar", "Sidecar", "#ffc55b", 0.9f, 45f),
            new("kamikaze", "Kamikaze", "#eef191", 0.9f, 35f),
            new("mojito", "Mojito", "#dffad9", 0.9f, 20f),
            new("bug_spray", "Bug Spray", "#33ff33", 0.9f, 45f),
            new("jack_rose", "Jack Rose", "#ff6633", 0.9f, 15f),
            new("yuyakita", "Yuyakita", "#e43414", 0.9f, 40f),
            new("sanraizusoda", "Sanraizusoda", "#f37d7b", 0.9f, 6f),
            new("konococo_rumtini", "Konococo Rumtini", "#421711", 0.9f, 20f),
            new("blue_hawaiian", "Blue Hawaiian", "#295875", 0.9f, 30f),
            new("daiquiri", "Daiquiri", "#b6d3a6", 0.9f, 35f),
            new("iced_coffee", "Iced Coffee", "#462b15", 0.9f, 0f),
            new("gibb_floats", "Gibb Floats", "#b22222", 0.9f, 0f),
            new("triple_citrus", "Triple Citrus", "#eeff00", 0.9f, 0f),
            new("lemonade", "Lemonade", "#ffe978", 0.9f, 0f),
            new("roy_rogers", "Roy Rogers", "#53090b", 0.9f, 0f),
            new("shirley_temple", "Shirley Temple", "#f43724", 0.9f, 0f),
            new("cuba_libre", "Cuba Libre", "#3e1b00", 0.9f, 50f),
            new("white_russian", "White Russian", "#a68340", 0.9f, 50f),
            new("irish_coffee", "Irish Coffee", "#874010", 0.9f, 30f),
            new("b52", "B-52", "#8f1733", 0.9f, 85f),
            new("hivemind_eraser", "Hivemind Eraser", "#ff80fc", 0.9f, 40f),
            new("allies_cocktail", "Allies Cocktail", "#60f8f8", 0.9f, 50f),
            new("changeling_sting", "Changeling Sting", "#2e6671", 0.9f, 50f),
            new("irish_car_bomb", "Irish Car Bomb", "#2e6671", 0.9f, 25f),
            new("syndicate_bomb", "Syndicate Bomb", "#2e6671", 0.9f, 90f),
            new("quadruple_sec", "Quadruple Sec", "#cc0000", 0.9f, 35f),
            new("between_the_sheets", "Between the Sheets", "#f4c35a", 0.9f, 55f),
            new("banzai_ti", "Banzai-Ti", "#fd3b00", 0.9f, 40f),
            new("bosozoku", "Bosozoku", "#d7d84f", 0.9f, 6f),
            new("maui_sunrise", "Maui Sunrise", "#f1922b", 0.9f, 15f),
            new("sangria", "Sangria", "#c4383b", 0.9f, 20f),
            new("arnold_palmer", "Arnold Palmer", "#ffb766", 0.9f, 0f),
            new("long_island_iced_tea", "Long Island Iced Tea", "#ff6633", 0.9f, 50f),
        };

        /// <summary>Parts are volumes; a mix makes as much as goes in.</summary>
        public static readonly Mix[] Mixes =
        {
            new("gin_and_tonic", ("gin", 1f), ("tonic_water", 2f)),
            new("rum_and_coke", ("rum", 1f), ("space_cola", 2f)),
            new("martini", ("gin", 2f), ("vermouth", 1f)),
            new("vodka_martini", ("vodka", 2f), ("vermouth", 1f)),
            new("whiskey_cola", ("whiskey", 1f), ("space_cola", 2f)),
            new("screwdriver", ("vodka", 1f), ("orange_juice", 2f)),
            new("bloody_mary", ("vodka", 1f), ("tomato_juice", 2f), ("lime_juice", 1f)),
            new("gargle_blaster", ("vodka", 1f), ("gin", 1f), ("whiskey", 1f), ("cognac", 1f), ("lemon_juice", 1f)),
            new("brave_bull", ("tequila", 2f), ("kahlua", 1f)),
            new("tequila_sunrise", ("tequila", 2f), ("orange_juice", 2f), ("grenadine", 1f)),
            new("irish_cream", ("whiskey", 2f), ("cream", 1f)),
            new("margarita", ("tequila", 2f), ("lime_juice", 1f), ("triple_sec", 1f)),
            new("whiskey_soda", ("whiskey", 2f), ("soda_water", 1f)),
            new("black_russian", ("vodka", 3f), ("kahlua", 2f)),
            new("manhattan", ("whiskey", 2f), ("vermouth", 1f)),
            new("vodka_and_tonic", ("vodka", 1f), ("tonic_water", 2f)),
            new("gin_fizz", ("gin", 1f), ("soda_water", 2f), ("lime_juice", 1f)),
            new("bahama_mama", ("creme_de_coconut", 1f), ("kahlua", 1f), ("rum", 2f), ("pineapple_juice", 1f)),
            new("antifreeze", ("vodka", 2f), ("cream", 1f), ("ice", 1f)),
            new("moscow_mule", ("sol_dry", 5f), ("vodka", 5f), ("lime_juice", 1f), ("ice", 1f)),
            new("painkiller", ("creme_de_coconut", 5f), ("pineapple_juice", 4f), ("orange_juice", 1f)),
            new("pina_colada", ("creme_de_coconut", 1f), ("pineapple_juice", 3f), ("rum", 1f), ("lime_juice", 1f)),
            new("iced_beer", ("beer", 5f), ("ice", 1f)),
            new("grog", ("rum", 1f), ("water", 1f)),
            new("andalusia", ("rum", 1f), ("whiskey", 1f), ("lemon_juice", 1f)),
            new("snow_white", ("beer", 1f), ("lemon_lime", 1f)),
            new("thirteen_loko", ("vodka", 1f), ("coffee", 1f), ("lime_juice", 1f)),
            new("whiskey_sour", ("whiskey", 1f), ("lemon_juice", 1f), ("sugar", 1f)),
            new("grasshopper", ("cream", 5f), ("creme_de_menthe", 5f), ("creme_de_cacao", 5f)),
            new("stinger", ("cognac", 10f), ("creme_de_menthe", 5f)),
            new("sugar_rush", ("sugar", 2f), ("lemon_juice", 1f), ("wine", 1f)),
            new("alexander", ("cognac", 1f), ("creme_de_cacao", 1f), ("cream", 1f)),
            new("sidecar", ("cognac", 2f), ("triple_sec", 1f), ("lemon_juice", 1f)),
            new("kamikaze", ("vodka", 1f), ("triple_sec", 1f), ("lime_juice", 1f)),
            new("mojito", ("rum", 1f), ("sugar", 1f), ("lime_juice", 1f), ("soda_water", 1f), ("menthol", 1f)),
            new("bug_spray", ("triple_sec", 2f), ("lemon_lime", 1f), ("rum", 2f), ("vodka", 1f)),
            new("jack_rose", ("grenadine", 1f), ("applejack", 2f), ("lime_juice", 1f)),
            new("yuyakita", ("tequila", 2f), ("lime_juice", 1f), ("yuyake", 1f)),
            new("sanraizusoda", ("yuyake", 1f), ("soda_water", 2f), ("ice", 1f), ("cream", 1f)),
            new("konococo_rumtini", ("coconut_rum", 2f), ("kahlua", 3f), ("coffee", 3f), ("sugar", 2f)),
            new("blue_hawaiian", ("coconut_rum", 2f), ("pineapple_juice", 1f), ("lemon_juice", 1f), ("curacao", 1f)),
            new("daiquiri", ("rum", 3f), ("lime_juice", 1f), ("sugar", 1f), ("ice", 1f)),
            new("iced_coffee", ("ice", 1f), ("coffee", 3f)),
            new("gibb_floats", ("dr_gibb", 5f), ("ice", 5f), ("cream", 5f)),
            new("triple_citrus", ("lemon_juice", 1f), ("lime_juice", 1f), ("orange_juice", 1f)),
            new("lemonade", ("lemon_juice", 2f), ("water", 2f), ("sugar", 1f), ("ice", 1f)),
            new("roy_rogers", ("space_cola", 2f), ("grenadine", 1f)),
            new("shirley_temple", ("sol_dry", 2f), ("grenadine", 1f)),
            new("cuba_libre", ("rum_and_coke", 3f), ("lime_juice", 1f)),
            new("white_russian", ("black_russian", 5f), ("cream", 3f)),
            new("irish_coffee", ("irish_cream", 1f), ("coffee", 1f)),
            new("b52", ("irish_cream", 1f), ("kahlua", 1f), ("cognac", 1f)),
            new("hivemind_eraser", ("black_russian", 2f), ("thirteen_loko", 1f), ("grenadine", 1f)),
            new("allies_cocktail", ("martini", 1f), ("vodka", 1f)),
            new("changeling_sting", ("screwdriver", 1f), ("lemon_lime", 2f)),
            new("irish_car_bomb", ("ale", 1f), ("irish_cream", 1f)),
            new("syndicate_bomb", ("beer", 1f), ("whiskey_cola", 1f)),
            new("quadruple_sec", ("triple_sec", 5f), ("triple_citrus", 5f), ("grenadine", 5f)),
            new("between_the_sheets", ("rum", 1f), ("sidecar", 4f)),
            new("banzai_ti", ("yuyake", 1f), ("triple_sec", 1f), ("gin", 1f), ("rum", 1f), ("tequila", 1f), ("vodka", 1f), ("triple_citrus", 2f), ("soda_water", 2f)),
            new("bosozoku", ("rice_beer", 1f), ("lemonade", 1f)),
            new("maui_sunrise", ("coconut_rum", 2f), ("pineapple_juice", 2f), ("yuyake", 1f), ("triple_citrus", 1f), ("lemon_lime", 4f)),
            new("sangria", ("wine", 10f), ("cognac", 3f), ("triple_citrus", 3f), ("soda_water", 3f), ("sugar", 1f)),
            new("arnold_palmer", ("iced_tea", 1f), ("lemonade", 1f)),
            new("long_island_iced_tea", ("vodka", 1f), ("gin", 1f), ("tequila", 1f), ("cuba_libre", 1f)),
        };
    }
}
#endif
