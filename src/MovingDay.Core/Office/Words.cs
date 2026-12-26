namespace MovingDay.Office;

/// <summary>What people in Port Otter write about.</summary>
static class Words
{
    public const string Rosa = "CN=Rosa Lindqvist/OU=Harbour/O=PortOtter";
    public const string Priya = "CN=Priya Nair/OU=Harbour/O=PortOtter";
    public const string Ben = "CN=Ben Achterberg/OU=Harbour/O=PortOtter";
    public const string WeiMing = "CN=Tan Wei Ming/OU=Workshop/O=PortOtter";

    public static readonly string[] Staff = [Priya, Priya, Priya, Ben, Ben, Rosa, WeiMing];

    public static readonly string[] Boats =
    [
        "Zoë", "Sea Cucumber", "Kucing Laut", "Second Wind", "Never Again II", "Tiga Ombak", "Old Promise", "Marlin", "Lady Fatimah", "Sotong Besar", "Patience", "Half Moon", "Sri Angin",
        "Quiet Motor", "Nine Lives", "Burung Camar", "Anchor Management", "Ikan Bilis", "Barnacle", "Monsoon Baby", "Señora Marea", "Bintang Timur", "Wet Socks", "Captain's Regret", "Teh Tarik",
        "Moon Rabbit", "Salt & Pepper", "海风", "Little Pelican", "Mostly Floating",
    ];

    public static readonly string[] Owners =
    [
        "Nguyễn Thị Hoa", "陳美玲", "José Muñoz", "Old Ibrahim", "Aisyah binti Rahman", "Fong Kah Wai", "Marguerite Dubois", "Ravi Chandran", "Siti Aminah", "Łukasz Zieliński", "Grace Okonkwo",
        "Lim Soon Huat", "Hamzah bin Yusof", "Ingrid Sørensen", "Kumar Pillai", "Mrs Abernathy", "Goh Siew Eng", "Tomáš Dvořák", "Fatimah & Sons", "The Rowing Club",
    ];

    public static readonly string[] Places = ["Pier 1", "Pier 2", "Pier 3", "Pier 4", "Slipway", "Fuel dock", "Fish market", "Lighthouse", "Harbour office", "Jetty steps"];

    public static readonly string[] Suppliers = ["Holm & Daughters", "Port Otter Ropes", "Three Gulls Electric", "Ah Fatt Ironworks", "Harbourside Timber", "Workshop"];

    public static readonly string[] AboutPermits =
    [
        "The fee is due before the boat arrives.", "Two keys for the gate were handed out.", "The owner pays in two parts.", "Shore power is included.", "No barbecue on the pier, please.",
        "The boat is a hand too long for this berth. We don't mind.", "An otter lives under this berth. It was here first.", "Please use the new ropes.", "The berth next to it stays free in July.",
    ];

    public static readonly (string Title, string Text, string[] Topics)[] Complaints =
    [
        ("Otters on my boat again", "There were three this morning, and one of them was asleep in the sink.", ["Otters"]),
        ("Music until two in the morning", "It was not even good music.", ["Noise", "Night"]),
        ("The shower is cold", "It has been cold since Tuesday. On Monday it was only lukewarm.", ["Showers"]),
        ("Somebody parks in front of the slipway", "It is always the same red car.", ["Parking"]),
        ("Too many lights at night", "I can read the newspaper in my bunk.", ["Lights", "Night"]),
        ("Too few lights at night", "I have walked into the same bollard twice.", ["Lights", "Night", "Safety"]),
        ("The smell at the fish market", "It smells of fish. I know. But more than usual.", ["Smell"]),
        ("An otter has taken my sandwich", "It looked at me the whole time.", ["Otters", "Food"]),
        ("Waves in the harbour", "Whoever drives the black dinghy should slow down.", ["Speed", "Safety"]),
        ("The gulls can open the bins now", "They work in pairs.", ["Rubbish", "Birds"]),
    ];

    public static readonly string[] Repairs =
    [
        "Lamp out", "Loose plank", "Rope worn through", "Ladder is slippery", "Tap drips", "Power socket is dead", "Paint the railing", "The gate doesn't close", "Bench is broken", "Hose & reel missing",
    ];

    public static readonly string[] AboutRepairs =
    [
        "Done in the morning, before the boats left.", "The part had to be ordered.", "It held for three weeks last time.", "Keep the old one. It still works a little.", "Please don't paint the otter door shut.",
    ];

    public static readonly string[] Parts = ["Lamp", "Cable, 5 m", "Plank", "Screws", "Rope, 12 m", "Paint", "Work, 2 h", "Hinge", "Tap"];

    public static readonly string[] Incidents =
    [
        "Fog: two boats touched", "Fuel spilled", "Anchor on the power cable", "Swimmer in the harbour mouth", "Dinghy adrift", "Small fire in a galley", "Otter in the engine room", "Somebody fell into the water",
    ];

    public static readonly string[] AboutIncidents =
    [
        "Nobody was hurt.", "The coast guard was told.", "The insurance wants photos.", "It was dark, and the lamp was out.", "It took twenty minutes.", "Everybody got a blanket and tea.",
    ];

    public static readonly string[] Weather = ["fog", "rain", "wind from the east", "calm", "swell"];

    public static readonly string[] Letters =
    [
        "Berth fees for the next year", "The harbour is closed on Friday", "Invitation to the harbour party", "Please don't feed the otters", "New opening hours", "The water will be off on Monday",
        "Lost & found: one shoe",
    ];

    public static readonly string[] AboutLetters =
    [
        "We're sorry for the trouble.", "Please tell your neighbours.", "If you have questions, come by the office.", "Coffee is at ten.", "The otters have been told, too.", "This replaces our letter from last month.",
    ];

    public static readonly string[] Recipients = ["All boat owners", "Berths A-1 to A-24", "Berths B-1 to B-24", "The fishermen", "The Rowing Club"];

    public static readonly string[] Replies =
    [
        "Thank you for telling us. Ben will have a look.", "It has been repaired.", "We have talked to the otters. They promised nothing.", "The red car belongs to the baker. We have asked nicely.",
        "That isn't our pier, but we have passed it on.", "We're sorry. It won't happen again.", "She called to say thank you.", "He would like to have this in writing, so here it is.",
    ];
}
