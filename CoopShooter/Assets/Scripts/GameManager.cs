using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// Het "brein" van het spel:
// - startmenu (1 speler, 2 spelers co-op, VR, afsluiten)
// - split-screen voor co-op (speler 1 links op toetsenbord/muis, speler 2 rechts op controller)
// - score, levens, munitie en reviven in beeld (HUD)
// - game over als iedereen neer is
// Zet dit script op een leeg object "GameManager", samen met WaveSpawner.
public enum GameState { Menu, Playing, Paused, GameOver }

[DefaultExecutionOrder(-100)]   // eerst de GameManager, zodat de docenten-instellingen overal op tijd zijn
public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    // True als spelers niet mogen bewegen/schieten (menu of game over)
    public static bool InputBlocked => Instance != null && Instance.State != GameState.Playing;

    [Header("Docenten-instellingen (optioneel: Create > CoopShooter > Spel Instellingen)")]
    public SpelInstellingen instellingen;

    [Header("Spelers (leeg laten = automatisch zoeken)")]
    public PlayerMovement player1;
    public PlayerMovement player2;
    public Color player1Color = new Color(0.3f, 0.55f, 1f);
    public Color player2Color = new Color(1f, 0.6f, 0.2f);

    [Header("Punten (om wapens te kopen)")]
    public int pointsPerScore = 10;      // 1 score = 10 punten
    public int waveBonus = 250;          // bonus per overleefde golf
    public int startPoints = 0;
    public int headshotBonus = 50;       // extra punten voor een kill met een headshot
    public int knifeBonus = 30;          // extra punten voor een kill met het mes

    [Header("Later meedoen (speler 2 via het pauzemenu)")]
    public int lateJoinPoints = 1000;          // extra punten in de pot als speler 2 later meedoet
    public int lateJoinPointsPerWave = 500;    // plus dit per golf die al gespeeld is

    [Header("Overig")]
    public WaveSpawner waveSpawner;
    public string gameTitle = "CO-OP SHOOTER";
    public bool showDamageNumbers = true;    // schade-getallen boven vijanden

    public GameState State { get; private set; } = GameState.Menu;
    public bool IsGameOver => State == GameState.GameOver;
    public int Score { get; private set; }
    public int Points { get; private set; }   // teampot: samen verdienen, samen uitgeven
    public int PlayerCount { get; private set; } = 1;
    public bool CoopAvailable => player2 != null && Gamepad.all.Count > 0;

    private static int restartWithPlayers;   // onthouden bij "opnieuw spelen"

    private readonly string[] mainMenuItems =
    {
        "Start - 1 speler",
        "Start - 2 spelers (co-op)",
        "Spelen in VR (komt later)",
        "Prestaties",
        "Winkel",
        "Uitrusting",
        "Instellingen",
        "Afsluiten"
    };

    // Extra schermen in het hoofdmenu
    private enum ExtraScreen { None, Achievements, Shop, Loadout }
    private ExtraScreen extraScreen = ExtraScreen.None;
    private int extraIndex;          // geselecteerde rij
    private int shopPlayer = 1;      // voor wie koop/kies je in de Winkel
    private string shopMessage = "";
    private const string JoinItem = "Speler 2 doet mee (controller)";
    private string[] PauseMenuItems => PlayerCount == 1 && CoopAvailable
        ? new[] { "Verder spelen", JoinItem, "Opnieuw beginnen", "Instellingen", "Naar hoofdmenu", "Afsluiten" }
        : new[] { "Verder spelen", "Opnieuw beginnen", "Instellingen", "Naar hoofdmenu", "Afsluiten" };
    private string[] MenuItems => State == GameState.Paused ? PauseMenuItems : mainMenuItems;
    private int menuIndex;
    private bool settingsOpen;
    private int settingsIndex;
    private float lastStickX;
    private float lastStickY;
    private string menuMessage = "";
    private Vector2 lastMousePos;

    private float styleScale = -1f;
    private GUIStyle titleStyle, bigStyle, textStyle, centerStyle, smallCenterStyle, rightStyle, rightSmallStyle, buttonStyle, perkLetterStyle, scoreCellStyle, smallLeftStyle, hudBigStyle;

    void Awake()
    {
        Instance = this;
        WalkableArea.Clear();
        PowerUps.Reset();
        Power.Reset();
        Quest.Reset();
        if (GetComponent<PingSystem>() == null) gameObject.AddComponent<PingSystem>();
        if (GetComponent<WeatherSystem>() == null) gameObject.AddComponent<WeatherSystem>();
        GameSettings.Load();
        if (GetComponent<Minimap>() == null) gameObject.AddComponent<Minimap>();
        if (waveSpawner == null) waveSpawner = GetComponent<WaveSpawner>();

        SpelInstellingen.Use(instellingen);
        if (instellingen != null) instellingen.ApplyToGame(this, waveSpawner);
        DamageNumbers.Enabled = showDamageNumbers;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Start()
    {
        FindPlayers();
        if (instellingen != null)
        {
            instellingen.ApplyToPlayer(player1);
            instellingen.ApplyToPlayer(player2);
        }

        if (restartWithPlayers > 0)
        {
            int n = restartWithPlayers;
            restartWithPlayers = 0;
            StartGame(n);
        }
        else
        {
            ShowMenu();
        }
    }

    void FindPlayers()
    {
        if (player1 == null && PlayerMovement.All.Count > 0) player1 = PlayerMovement.All[0];
        if (player2 == null)
        {
            foreach (PlayerMovement p in PlayerMovement.All)
            {
                if (p != player1) { player2 = p; break; }
            }
        }
    }

    public void AddScore(int amount)
    {
        if (State != GameState.Playing) return;
        Score += amount;
        Points += amount * pointsPerScore * (PowerUps.DoublePoints ? 2 : 1);
    }

    public void AddPoints(int amount)
    {
        if (State == GameState.Playing) Points += amount;
    }

    // Geeft true als het gelukt is (genoeg punten)
    public bool SpendPoints(int cost, PlayerMovement buyer = null)
    {
        if (Points < cost) return false;
        Points -= cost;
        if (buyer != null && buyer.Stats != null) buyer.Stats.PointsSpent += cost;
        return true;
    }

    // Een vijand is uitgeschakeld (door een speler, of door iets anders als killer leeg is)
    public void AddKill(int score, PlayerMovement killer, bool headshot, bool melee)
    {
        if (State != GameState.Playing) return;
        Score += score;

        int points = score * pointsPerScore;
        if (headshot) points += headshotBonus;
        if (melee) points += knifeBonus;
        points = Mathf.RoundToInt(points * GameSettings.PointsMul);   // moeilijkheid: makkelijker = meer punten
        if (PowerUps.DoublePoints) points *= 2;
        if (waveSpawner != null && waveSpawner.CurrentSpecial == SpecialRound.Goud) points *= 2;   // gouden ronde
        Points += points;

        if (killer != null)
        {
            Achievements.Add("kills");
            if (headshot) Achievements.Add("headshots");
            if (melee) Achievements.Add("knife");
        }

        if (killer != null && killer.Stats != null)
        {
            killer.Stats.Kills++;
            if (headshot) killer.Stats.Headshots++;
            if (melee) killer.Stats.KnifeKills++;
            killer.Stats.PointsEarned += points;
        }
    }

    public bool NewHighscore { get; private set; }
    public float PlayTime { get; private set; }   // hoe lang dit potje al duurt (voor het eindscherm)
    public int CoinsThisGame { get; private set; }

    // Punten in beeld: wat er net bij kwam (groen) of af ging (rood)
    private int lastPointsSeen;
    private int pointsChange;
    private float pointsChangeUntil;

    void TrackPointsChange()
    {
        if (Points == lastPointsSeen) return;
        int diff = Points - lastPointsSeen;
        // Zelfde richting kort na elkaar optellen (+10 +10 +10 = +30)
        if (Time.unscaledTime < pointsChangeUntil && Mathf.Sign(diff) == Mathf.Sign(pointsChange)) pointsChange += diff;
        else pointsChange = diff;
        pointsChangeUntil = Time.unscaledTime + 1.5f;
        lastPointsSeen = Points;
    }

    static string FormatPoints(int value)
    {
        return value.ToString("#,0", System.Globalization.CultureInfo.InvariantCulture).Replace(",", ".");
    }

    public void WaveCleared(int wave)
    {
        bool nobodyDown = true;
        foreach (PlayerMovement p in PlayerMovement.All) if (p.Stats != null && p.Stats.Downs > 0) nobodyDown = false;
        Achievements.WaveReached(wave, nobodyDown);

        AddPoints(waveBonus);
        foreach (PlayerMovement p in PlayerMovement.All)
        {
            p.ShowMessage($"Golf {wave} overleefd! +{waveBonus} punten", 3f);
            Gun gun = p.GetComponentInChildren<Gun>();
            if (gun != null)
            {
                gun.RefillGrenades();
                gun.GiveSpareMagazine();   // nooit helemaal zonder munitie een nieuwe golf in
            }
        }

        // Wie af was, komt terug naast een teamgenoot
        PlayerMovement anchor = null;
        foreach (PlayerMovement p in PlayerMovement.All) if (!p.IsDown) { anchor = p; break; }
        if (anchor == null) return;
        foreach (PlayerMovement p in PlayerMovement.All)
        {
            if (!p.IsOut) continue;
            p.Respawn(SpotNear(anchor));
            p.ShowMessage("Je bent terug! Je teamgenoot heeft de golf overleefd", 3f);
        }
    }

    static Vector3 SpotNear(PlayerMovement anchor)
    {
        CharacterController cc = anchor.GetComponent<CharacterController>();
        Vector3 feet = cc != null ? new Vector3(anchor.transform.position.x, cc.bounds.min.y, anchor.transform.position.z) : anchor.transform.position;
        for (int i = 0; i < 10; i++)
        {
            Vector2 r = Random.insideUnitCircle.normalized * Random.Range(1.2f, 2.5f);
            if (NavMesh.SamplePosition(feet + new Vector3(r.x, 0f, r.y), out NavMeshHit hit, 1.5f, NavMesh.AllAreas)) return hit.position;
        }
        return feet;
    }

    // Speler 2 doet halverwege mee (via het pauzemenu), met extra punten om wapens te kopen
    void JoinPlayer2()
    {
        if (player2 == null || player1 == null || !CoopAvailable) return;

        PlayerCount = 2;
        ConfigurePlayers(2);
        Shop.ApplyLoadout(player2, 2);
        player2.Respawn(SpotNear(player1));

        int wave = waveSpawner != null ? waveSpawner.CurrentWave : 0;
        int bonus = lateJoinPoints + lateJoinPointsPerWave * Mathf.Max(0, wave - 1);
        Points += bonus;

        Resume();
        player1.ShowMessage($"Speler 2 doet mee! +{bonus} punten in de pot", 4f);
        player2.ShowMessage($"Welkom! Er zijn {bonus} extra punten om wapens te kopen", 4f);
        SoundManager.Play2D(Sfx.WaveStart, 0.8f);
    }

    // ---------- Spelverloop ----------

    void ShowMenu()
    {
        State = GameState.Menu;
        Time.timeScale = 0f;
        ConfigurePlayers(1);
        MouseLook.LockCursor(false);
        menuIndex = 0;
    }

    public void StartGame(int players)
    {
        if (players == 2 && !CoopAvailable) players = 1;
        PlayerCount = players;
        ConfigurePlayers(players);

        // Spullen uit de Winkel: startwapen en wapen-skin
        Achievements.ResetGameCounters();
        Shop.ApplyLoadout(player1, 1);
        if (players == 2) Shop.ApplyLoadout(player2, 2);

        // Speler 2 begint naast speler 1 (niet ergens achter een raam of een dichte deur)
        if (players == 2 && player1 != null && player2 != null && MapAnalysis.Ready
            && MapAnalysis.ZoneOf(player2.transform.position) != MapAnalysis.ZoneOf(player1.transform.position))
        {
            player2.Respawn(SpotNear(player1));
        }

        Score = 0;
        Points = startPoints + GameSettings.StartBonus;
        PlayTime = 0f;
        lastPointsSeen = Points;
        State = GameState.Playing;
        Time.timeScale = 1f;
        MouseLook.LockCursor(true);
    }

    void ConfigurePlayers(int count)
    {
        bool coop = count == 2 && player2 != null;

        if (player1 != null)
        {
            Setup(player1, "Speler 1", player1Color,
                  coop ? PlayerInputMode.KeyboardMouse : PlayerInputMode.Both,
                  coop ? new Rect(0f, 0f, 0.5f, 1f) : new Rect(0f, 0f, 1f, 1f), true);
        }

        if (player2 != null)
        {
            player2.gameObject.SetActive(coop);
            if (coop)
            {
                Setup(player2, "Speler 2", player2Color, PlayerInputMode.Gamepad, new Rect(0.5f, 0f, 0.5f, 1f), false);
            }
        }
    }

    void Setup(PlayerMovement p, string playerName, Color color, PlayerInputMode mode, Rect viewport, bool audio)
    {
        p.playerName = playerName;
        p.SetBodyColor(Shop.BodyColor(p == player2 ? 2 : 1, color));   // skin uit de Winkel

        if (p.Controls != null)
        {
            p.Controls.mode = mode;
            p.Controls.gamepadIndex = 0;
        }

        if (p.PlayerCamera != null)
        {
            p.PlayerCamera.rect = viewport;
            AudioListener listener = p.PlayerCamera.GetComponent<AudioListener>();
            if (listener != null) listener.enabled = audio; // er mag maar één "oor" zijn
        }
    }

    void Update()
    {
        PlayerInputSource.UpdateLastDevice();
        UpdateFps();

        switch (State)
        {
            case GameState.Menu:
                if (settingsOpen) UpdateSettings();
                else if (extraScreen != ExtraScreen.None) UpdateExtraScreen();
                else UpdateMenu();
                break;

            case GameState.Playing:
                TrackPointsChange();
                PlayTime += Time.deltaTime;
                if (PausePressed()) Pause();
                else if (PlayerMovement.All.Count > 0 && AllPlayersDown()) GameOver();
                break;

            case GameState.Paused:
                if (settingsOpen) UpdateSettings();
                else if (PausePressed()) Resume();
                else UpdateMenu();
                break;

            case GameState.GameOver:
                Keyboard kb = Keyboard.current;
                bool restart = (kb != null && kb.rKey.wasPressedThisFrame) || AnyPad(p => p.startButton.wasPressedThisFrame);
                bool toMenu = (kb != null && kb.mKey.wasPressedThisFrame) || AnyPad(p => p.selectButton.wasPressedThisFrame);
                if (restart) Restart();
                else if (toMenu) BackToMenu();
                break;
        }
    }

    bool PausePressed()
    {
        Keyboard kb = Keyboard.current;
        return (kb != null && kb.escapeKey.wasPressedThisFrame) || AnyPad(p => p.startButton.wasPressedThisFrame);
    }

    public void Pause()
    {
        State = GameState.Paused;
        Time.timeScale = 0f;
        MouseLook.LockCursor(false);
        menuIndex = 0;
        menuMessage = "";
    }

    public void Resume()
    {
        State = GameState.Playing;
        Time.timeScale = 1f;
        MouseLook.LockCursor(true);
    }

    bool AllPlayersDown()
    {
        foreach (PlayerMovement p in PlayerMovement.All)
        {
            if (p.Health == null || !p.Health.IsDead || p.SelfReviving) return false;
            if (PlayerCount == 1 && p.Perks != null && p.Perks.Has(PerkType.SnelOprapen)) return false;   // staat zo zelf op
        }
        return true;
    }

    void GameOver()
    {
        State = GameState.GameOver;
        Time.timeScale = 0f;
        MouseLook.LockCursor(false);
        SoundManager.Play2D(Sfx.GameOver);
        int reached = waveSpawner != null ? waveSpawner.CurrentWave : 0;
        NewHighscore = PlayerStats.SubmitHighscore(reached, Score);

        // Munten: 1 per gehaalde golf (plus wat je met prestaties verdiend hebt)
        CoinsThisGame = Mathf.Max(0, reached - 1);
        Achievements.AddCoins(CoinsThisGame);
        Debug.Log($"GAME OVER! Score: {Score}");
    }

    void Restart()
    {
        restartWithPlayers = PlayerCount;
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }

    void BackToMenu()
    {
        restartWithPlayers = 0;
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }

    void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    static bool AnyPad(System.Func<Gamepad, bool> check)
    {
        foreach (Gamepad pad in Gamepad.all)
        {
            if (check(pad)) return true;
        }
        return false;
    }

    // ---------- Menu ----------

    void UpdateMenu()
    {
        int dir = 0;
        Keyboard kb = Keyboard.current;

        if (kb != null)
        {
            if (kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame) dir = -1;
            if (kb.sKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame) dir = 1;
        }
        if (AnyPad(p => p.dpad.up.wasPressedThisFrame)) dir = -1;
        if (AnyPad(p => p.dpad.down.wasPressedThisFrame)) dir = 1;

        float stickY = 0f;
        foreach (Gamepad pad in Gamepad.all)
        {
            float y = pad.leftStick.ReadValue().y;
            if (Mathf.Abs(y) > Mathf.Abs(stickY)) stickY = y;
        }
        if (stickY > 0.6f && lastStickY <= 0.6f) dir = -1;
        if (stickY < -0.6f && lastStickY >= -0.6f) dir = 1;
        lastStickY = stickY;

        if (dir != 0)
        {
            menuIndex = (menuIndex + dir + MenuItems.Length) % MenuItems.Length;
            menuMessage = "";
            SoundManager.Play2D(Sfx.MenuSelect, 0.5f);
        }

        bool confirm = (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame))
                       || AnyPad(p => p.buttonSouth.wasPressedThisFrame);
        if (confirm) ActivateMenuItem(menuIndex);
    }

    void ActivateMenuItem(int i)
    {
        SoundManager.Play2D(Sfx.MenuSelect);

        if (State == GameState.Paused)
        {
            switch (MenuItems[i])
            {
                case "Verder spelen": Resume(); break;
                case JoinItem: JoinPlayer2(); break;
                case "Opnieuw beginnen": Restart(); break;
                case "Instellingen": OpenSettings(); break;
                case "Naar hoofdmenu": BackToMenu(); break;
                case "Afsluiten": Quit(); break;
            }
            return;
        }

        switch (MenuItems[i])
        {
            case "Start - 1 speler":
                StartGame(1);
                break;
            case "Start - 2 spelers (co-op)":
                if (CoopAvailable) StartGame(2);
                else menuMessage = player2 == null
                    ? "Er is nog geen tweede speler in de scene (maak Player2 aan)."
                    : "Sluit een controller aan voor speler 2.";
                break;
            case "Spelen in VR (komt later)":
                menuMessage = "De VR-versie bouwen we later!";
                break;
            case "Prestaties":
                extraScreen = ExtraScreen.Achievements;
                extraIndex = 0;
                listFirst = 0;
                break;
            case "Winkel":
                extraScreen = ExtraScreen.Shop;
                extraIndex = 0;
                listFirst = 0;
                shopMessage = "";
                break;
            case "Uitrusting":
                extraScreen = ExtraScreen.Loadout;
                extraIndex = 1;
                break;
            case "Instellingen":
                OpenSettings();
                break;
            case "Afsluiten":
                Quit();
                break;
        }
    }

    // ---------- Prestaties en Winkel ----------

    void UpdateExtraScreen()
    {
        Keyboard kb = Keyboard.current;
        int dirY = 0, dirX = 0;
        if (kb != null)
        {
            if (kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame) dirY = -1;
            if (kb.sKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame) dirY = 1;
            if (kb.aKey.wasPressedThisFrame || kb.leftArrowKey.wasPressedThisFrame) dirX = -1;
            if (kb.dKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame) dirX = 1;
        }
        if (AnyPad(p => p.dpad.up.wasPressedThisFrame)) dirY = -1;
        if (AnyPad(p => p.dpad.down.wasPressedThisFrame)) dirY = 1;
        if (AnyPad(p => p.dpad.left.wasPressedThisFrame)) dirX = -1;
        if (AnyPad(p => p.dpad.right.wasPressedThisFrame)) dirX = 1;

        Vector2 stick = Vector2.zero;
        foreach (Gamepad pad in Gamepad.all)
        {
            Vector2 v = pad.leftStick.ReadValue();
            if (v.magnitude > stick.magnitude) stick = v;
        }
        if (stick.y > 0.6f && lastStickY <= 0.6f) dirY = -1;
        if (stick.y < -0.6f && lastStickY >= -0.6f) dirY = 1;
        if (stick.x > 0.6f && lastStickX <= 0.6f) dirX = 1;
        if (stick.x < -0.6f && lastStickX >= -0.6f) dirX = -1;
        lastStickY = stick.y;
        lastStickX = stick.x;

        bool confirm = (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame))
                       || AnyPad(p => p.buttonSouth.wasPressedThisFrame);
        bool back = (kb != null && kb.escapeKey.wasPressedThisFrame) || AnyPad(p => p.buttonEast.wasPressedThisFrame || p.startButton.wasPressedThisFrame);

        if (back)
        {
            shopMessage = "";
            extraScreen = ExtraScreen.None;
            SoundManager.Play2D(Sfx.MenuSelect);
            return;
        }

        int rows = extraScreen == ExtraScreen.Achievements ? Achievements.All.Count
                 : extraScreen == ExtraScreen.Loadout ? LoadoutRows
                 : Shop.Items.Count + 1;   // winkel: rij 0 = speler kiezen
        if (dirY != 0)
        {
            extraIndex = (extraIndex + dirY + rows) % rows;
            followSelection = true;
            SoundManager.Play2D(Sfx.MenuSelect, 0.5f);
        }

        // Muiswiel: de lijst scrollen
        Mouse mouseDev = Mouse.current;
        if (mouseDev != null)
        {
            float wheel = mouseDev.scroll.ReadValue().y;
            if (Mathf.Abs(wheel) > 0.1f)
            {
                listFirst += wheel > 0f ? -1 : 1;
                followSelection = false;
            }
        }

        if (extraScreen == ExtraScreen.Loadout)
        {
            if (extraIndex == 0 && (dirX != 0 || confirm)) { shopPlayer = shopPlayer == 1 ? 2 : 1; SoundManager.Play2D(Sfx.MenuSelect, 0.5f); }
            else if (extraIndex > 0 && extraIndex < LoadoutRows - 1 && (dirX != 0 || confirm)) LoadoutCycle(extraIndex, dirX == 0 ? 1 : dirX);
            else if (extraIndex == LoadoutRows - 1 && confirm) { extraScreen = ExtraScreen.None; SoundManager.Play2D(Sfx.MenuSelect); }
            return;
        }

        if (extraScreen != ExtraScreen.Shop) return;

        // Rij 0: voor speler 1 of 2
        if (extraIndex == 0 && (dirX != 0 || confirm))
        {
            shopPlayer = shopPlayer == 1 ? 2 : 1;
            SoundManager.Play2D(Sfx.MenuSelect, 0.5f);
            return;
        }
        if (confirm && extraIndex > 0) ShopAction(Shop.Items[extraIndex - 1]);
    }

    // ---------- Uitrusting ----------

    const int LoadoutRows = 5;   // speler, skin, wapen-skin, startwapen, terug

    static Shop.Kind LoadoutKind(int row) => row == 1 ? Shop.Kind.Skin : row == 2 ? Shop.Kind.WeaponSkin : Shop.Kind.StartWeapon;

    void LoadoutCycle(int row, int dir)
    {
        Shop.Kind kind = LoadoutKind(row);
        if (Shop.OwnedOf(kind).Count <= 1)
        {
            shopMessage = "Je hebt hier nog maar één keuze. Koop meer in de Winkel!";
            SoundManager.Play2D(Sfx.Empty);
            return;
        }
        Shop.Cycle(kind, shopPlayer, dir);
        shopMessage = "";
        SoundManager.Play2D(Sfx.MenuSelect, 0.6f);
        ConfigurePlayers(1);   // skin meteen op de speler zetten
    }

    void DrawLoadout(float s)
    {
        DrawExtraBackground(s, "UITRUSTING");
        Vector2 mouse = Event.current.mousePosition;

        float rowW = Mathf.Min(Screen.width * 0.55f, 760f * s), rowH = 64f * s, gap = 12f * s;
        float x = Screen.width * 0.08f + (Screen.width * 0.55f - rowW) / 2f, y0 = 200f * s;
        string[] labels = { "Speler", "Skin", "Wapen-skin", "Startwapen", "Terug" };

        for (int i = 0; i < LoadoutRows; i++)
        {
            Rect row = new Rect(x, y0 + i * (rowH + gap), rowW, rowH);
            if (Event.current.type == EventType.MouseMove && row.Contains(mouse)) extraIndex = i;
            bool selected = i == extraIndex;
            GUI.color = selected ? new Color(1f, 0.85f, 0.3f, 0.25f) : new Color(1f, 1f, 1f, 0.06f);
            GUI.DrawTexture(row, Texture2D.whiteTexture);
            GUI.color = Color.white;

            if (i == LoadoutRows - 1)
            {
                if (GUI.Button(row, selected ? ">  Terug  <" : "Terug", buttonStyle)) extraScreen = ExtraScreen.None;
                continue;
            }

            ShadowLabel(new Rect(row.x + 18f * s, row.y, rowW * 0.35f, rowH), labels[i], textStyle);
            string value;
            if (i == 0) value = $"Speler {shopPlayer}";
            else
            {
                Shop.Item item = Shop.Selected(LoadoutKind(i), shopPlayer);
                value = item.name.Contains(":") ? item.name.Substring(item.name.IndexOf(':') + 1).Trim() : item.name;
                if (item.color.a > 0f)
                {
                    GUI.color = item.color;
                    GUI.DrawTexture(new Rect(row.x + rowW * 0.42f, row.y + 16f * s, rowH - 32f * s, rowH - 32f * s), Texture2D.whiteTexture);
                    GUI.color = Color.white;
                }
            }

            // < waarde >  (klikbaar)
            Rect left = new Rect(row.x + rowW * 0.5f, row.y + 8f * s, rowH - 16f * s, rowH - 16f * s);
            Rect right = new Rect(row.xMax - rowH + 8f * s, row.y + 8f * s, rowH - 16f * s, rowH - 16f * s);
            ShadowLabel(new Rect(left.xMax, row.y, right.x - left.xMax, rowH), value, centerStyle);
            bool clickedLeft = GUI.Button(left, "<", buttonStyle);
            bool clickedRight = GUI.Button(right, ">", buttonStyle);
            if (clickedLeft || clickedRight)
            {
                extraIndex = i;
                int dir = clickedLeft ? -1 : 1;
                if (i == 0) shopPlayer = shopPlayer == 1 ? 2 : 1;
                else LoadoutCycle(i, dir);
            }
        }

        // Voorbeeld: zo zie je eruit
        Rect preview = new Rect(Screen.width * 0.68f, y0, Screen.width * 0.24f, 4f * (rowH + gap));
        GUI.color = new Color(1f, 1f, 1f, 0.05f);
        GUI.DrawTexture(preview, Texture2D.whiteTexture);
        Color body = Shop.BodyColor(shopPlayer, shopPlayer == 1 ? player1Color : player2Color);
        Shop.Item ws = Shop.Selected(Shop.Kind.WeaponSkin, shopPlayer);
        Color weapon = ws.color.a > 0f ? ws.color : new Color(0.2f, 0.2f, 0.22f);
        float cx = preview.center.x, top = preview.y + 30f * s;
        GUI.color = body;
        GUI.DrawTexture(new Rect(cx - 30f * s, top, 60f * s, 60f * s), Texture2D.whiteTexture);              // hoofd
        GUI.DrawTexture(new Rect(cx - 50f * s, top + 70f * s, 100f * s, 120f * s), Texture2D.whiteTexture);   // lijf
        GUI.DrawTexture(new Rect(cx - 45f * s, top + 195f * s, 38f * s, 80f * s), Texture2D.whiteTexture);    // benen
        GUI.DrawTexture(new Rect(cx + 7f * s, top + 195f * s, 38f * s, 80f * s), Texture2D.whiteTexture);
        GUI.color = weapon;
        GUI.DrawTexture(new Rect(cx + 20f * s, top + 110f * s, 110f * s, 22f * s), Texture2D.whiteTexture);   // wapen
        GUI.color = Color.white;
        ShadowLabel(new Rect(preview.x, preview.yMax - 40f * s, preview.width, 30f * s),
            Shop.Selected(Shop.Kind.StartWeapon, shopPlayer).name.Replace("Startwapen: ", "Start met: "), smallCenterStyle);

        if (!string.IsNullOrEmpty(shopMessage))
        {
            GUI.color = new Color(1f, 0.85f, 0.3f);
            ShadowLabel(new Rect(0, Screen.height - 95f * s, Screen.width, 32f * s), shopMessage, smallCenterStyle);
            GUI.color = Color.white;
        }
        ShadowLabel(new Rect(0, Screen.height - 60f * s, Screen.width, 30f * s),
            MenuKey("Klik op < en >, of W/S + A/D    Nieuwe skins en wapens koop je in de Winkel    Escape: terug",
                    "D-pad omhoog/omlaag: kiezen    D-pad links/rechts: wisselen    Nieuwe spullen koop je in de Winkel    Rondje: terug"), smallCenterStyle);
    }

    void ShopAction(Shop.Item item)
    {
        bool had = Shop.Owns(item);
        shopMessage = Shop.BuyOrSelect(item, shopPlayer);
        SoundManager.Play2D(Shop.Owns(item) ? (had ? Sfx.MenuSelect : Sfx.Pickup) : Sfx.Empty);
    }

    void DrawExtraBackground(float s, string title)
    {
        GUI.color = new Color(0f, 0f, 0f, 0.85f);
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = Color.white;
        ShadowLabel(new Rect(0, 30f * s, Screen.width, 90f * s), title, titleStyle);
        GUI.color = new Color(1f, 0.85f, 0.3f);
        ShadowLabel(new Rect(0, 120f * s, Screen.width, 36f * s), $"Munten: {Achievements.Coins}", centerStyle);
        GUI.color = Color.white;
    }

    // Lijst die je kunt scrollen: met het muiswiel, of hij loopt mee als je met W/S of de D-pad kiest
    private int listFirst;
    private bool followSelection = true;

    int FirstVisibleRow(int rows, int visible)
    {
        if (followSelection)
        {
            if (extraIndex < listFirst) listFirst = extraIndex;
            if (extraIndex >= listFirst + visible) listFirst = extraIndex - visible + 1;
        }
        listFirst = Mathf.Clamp(listFirst, 0, Mathf.Max(0, rows - visible));
        return listFirst;
    }

    // Pijltjes boven/onder de lijst als er meer is
    void DrawScrollHints(float x, float yTop, float yBottom, float width, int first, int visible, int rows, float s)
    {
        GUI.color = new Color(1f, 1f, 1f, 0.7f);
        if (first > 0) ShadowLabel(new Rect(x, yTop - 30f * s, width, 28f * s), "( meer boven - scroll omhoog )", smallCenterStyle);
        if (first + visible < rows) ShadowLabel(new Rect(x, yBottom + 2f * s, width, 28f * s), "( meer onder - scroll omlaag )", smallCenterStyle);
        GUI.color = Color.white;
    }

    void DrawAchievements(float s)
    {
        DrawExtraBackground(s, "PRESTATIES");
        ShadowLabel(new Rect(0, 160f * s, Screen.width, 30f * s),
            $"{Achievements.UnlockedCount()} van de {Achievements.All.Count} gehaald  -  elke prestatie geeft munten voor de Winkel", smallCenterStyle);

        float rowW = Mathf.Min(Screen.width * 0.85f, 1100f * s), rowH = 58f * s, gap = 8f * s;
        float x = (Screen.width - rowW) / 2f, y0 = 205f * s;
        int visible = Mathf.Max(3, Mathf.FloorToInt((Screen.height - y0 - 80f * s) / (rowH + gap)));
        int first = FirstVisibleRow(Achievements.All.Count, visible);

        for (int i = first; i < Mathf.Min(Achievements.All.Count, first + visible); i++)
        {
            Achievements.Def d = Achievements.All[i];
            bool done = Achievements.IsUnlocked(d.id);
            Rect row = new Rect(x, y0 + (i - first) * (rowH + gap), rowW, rowH);

            GUI.color = i == extraIndex ? new Color(1f, 0.85f, 0.3f, 0.25f) : done ? new Color(0.3f, 1f, 0.4f, 0.12f) : new Color(1f, 1f, 1f, 0.05f);
            GUI.DrawTexture(row, Texture2D.whiteTexture);
            GUI.color = done ? new Color(0.5f, 1f, 0.55f) : Color.white;
            ShadowLabel(new Rect(row.x + 16f * s, row.y + 2f * s, rowW * 0.5f, rowH * 0.5f), (done ? "[GEHAALD] " : "") + d.name, textStyle);
            GUI.color = new Color(1f, 1f, 1f, 0.75f);
            ShadowLabel(new Rect(row.x + 16f * s, row.y + rowH * 0.48f, rowW * 0.62f, rowH * 0.5f), d.description, smallLeftStyle);
            GUI.color = Color.white;
            ShadowLabel(new Rect(row.x + rowW * 0.62f, row.y, rowW * 0.2f, rowH), Achievements.Progress(d), scoreCellStyle);
            GUI.color = new Color(1f, 0.85f, 0.3f);
            ShadowLabel(new Rect(row.xMax - 170f * s, row.y, 155f * s, rowH), $"+{d.reward} munten", rightSmallStyle);
            GUI.color = Color.white;
        }

        DrawScrollHints(x, y0, y0 + visible * (rowH + gap), rowW, first, visible, Achievements.All.Count, s);
        ShadowLabel(new Rect(0, Screen.height - 60f * s, Screen.width, 30f * s), MenuKey("Muiswiel of W/S: scrollen    Escape: terug", "D-pad of stick: scrollen    Rondje: terug"), smallCenterStyle);
    }

    void DrawShop(float s)
    {
        DrawExtraBackground(s, "WINKEL");

        float rowW = Mathf.Min(Screen.width * 0.7f, 900f * s), rowH = 48f * s, gap = 6f * s;
        float x = (Screen.width - rowW) / 2f, y0 = 195f * s;
        int rows = Shop.Items.Count + 1;
        int visible = Mathf.Max(3, Mathf.FloorToInt((Screen.height - y0 - 110f * s) / (rowH + gap)));
        int first = FirstVisibleRow(rows, visible);

        for (int i = first; i < Mathf.Min(rows, first + visible); i++)
        {
            Rect row = new Rect(x, y0 + (i - first) * (rowH + gap), rowW, rowH);
            if (Event.current.type == EventType.MouseMove && row.Contains(Event.current.mousePosition)) { extraIndex = i; followSelection = false; }
            bool selected = i == extraIndex;
            GUI.color = selected ? new Color(1f, 0.85f, 0.3f, 0.25f) : new Color(1f, 1f, 1f, 0.06f);
            GUI.DrawTexture(row, Texture2D.whiteTexture);
            GUI.color = Color.white;

            // Klikken met de muis
            if (GUI.Button(row, GUIContent.none, GUIStyle.none))
            {
                extraIndex = i;
                if (i == 0) shopPlayer = shopPlayer == 1 ? 2 : 1;
                else ShopAction(Shop.Items[i - 1]);
            }

            if (i == 0)
            {
                Color pc = shopPlayer == 1 ? player1Color : player2Color;
                GUI.color = pc;
                ShadowLabel(new Rect(row.x + 16f * s, row.y, rowW - 32f * s, rowH),
                    $"Kiezen voor:   <  Speler {shopPlayer}  >      (links/rechts om te wisselen)", textStyle);
                GUI.color = Color.white;
                continue;
            }

            Shop.Item item = Shop.Items[i - 1];
            bool owned = Shop.Owns(item);
            bool inUse = Shop.IsSelected(item, shopPlayer);

            // Kleurvakje voor skins
            if (item.color.a > 0f)
            {
                GUI.color = item.color;
                GUI.DrawTexture(new Rect(row.x + 12f * s, row.y + 10f * s, rowH - 20f * s, rowH - 20f * s), Texture2D.whiteTexture);
                GUI.color = Color.white;
            }
            ShadowLabel(new Rect(row.x + rowH + 4f * s, row.y, rowW * 0.6f, rowH), item.name, textStyle);

            string state = inUse ? "In gebruik" : owned ? "Gekocht (klik = gebruiken)" : $"Kopen: {item.price} munten";
            GUI.color = inUse ? new Color(0.5f, 1f, 0.55f) : owned ? Color.white
                       : Achievements.Coins >= item.price ? new Color(1f, 0.85f, 0.3f) : new Color(1f, 0.5f, 0.45f);
            ShadowLabel(new Rect(row.xMax - 330f * s, row.y, 315f * s, rowH), state, rightSmallStyle);
            GUI.color = Color.white;
        }

        DrawScrollHints(x, y0, y0 + visible * (rowH + gap), rowW, first, visible, rows, s);

        if (!string.IsNullOrEmpty(shopMessage))
        {
            GUI.color = new Color(1f, 0.85f, 0.3f);
            ShadowLabel(new Rect(0, Screen.height - 95f * s, Screen.width, 32f * s), shopMessage, smallCenterStyle);
            GUI.color = Color.white;
        }
        ShadowLabel(new Rect(0, Screen.height - 60f * s, Screen.width, 30f * s),
            MenuKey("Muiswiel: scrollen    Klik of Enter: kopen en meteen gebruiken    Wisselen kan ook in Uitrusting    Escape: terug",
                    "D-pad: kiezen    Kruisje: kopen en meteen gebruiken    Wisselen kan ook in Uitrusting    Rondje: terug"), smallCenterStyle);
    }

    void DrawAchievementPopup(float s)
    {
        if (!Achievements.HasPopup) return;
        float w = Mathf.Min(Screen.width * 0.6f, 760f * s);
        Rect r = new Rect((Screen.width - w) / 2f, Screen.height * 0.12f, w, 56f * s);
        GUI.color = new Color(0f, 0f, 0f, 0.75f);
        GUI.DrawTexture(r, Texture2D.whiteTexture);
        GUI.color = new Color(1f, 0.85f, 0.3f);
        GUI.DrawTexture(new Rect(r.x, r.yMax - 4f * s, r.width, 4f * s), Texture2D.whiteTexture);
        ShadowLabel(r, Achievements.PopupText, centerStyle);
        GUI.color = Color.white;
    }

    // ---------- Instellingen ----------

    void OpenSettings()
    {
        settingsOpen = true;
        settingsIndex = 0;
    }

    void CloseSettings()
    {
        settingsOpen = false;
        SoundManager.Play2D(Sfx.MenuSelect);
    }

    void UpdateSettings()
    {
        Keyboard kb = Keyboard.current;
        int dirY = 0, dirX = 0;

        if (kb != null)
        {
            if (kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame) dirY = -1;
            if (kb.sKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame) dirY = 1;
            if (kb.aKey.wasPressedThisFrame || kb.leftArrowKey.wasPressedThisFrame) dirX = -1;
            if (kb.dKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame) dirX = 1;
        }
        if (AnyPad(p => p.dpad.up.wasPressedThisFrame)) dirY = -1;
        if (AnyPad(p => p.dpad.down.wasPressedThisFrame)) dirY = 1;
        if (AnyPad(p => p.dpad.left.wasPressedThisFrame)) dirX = -1;
        if (AnyPad(p => p.dpad.right.wasPressedThisFrame)) dirX = 1;

        Vector2 stick = Vector2.zero;
        foreach (Gamepad pad in Gamepad.all)
        {
            Vector2 v = pad.leftStick.ReadValue();
            if (v.magnitude > stick.magnitude) stick = v;
        }
        if (stick.y > 0.6f && lastStickY <= 0.6f) dirY = -1;
        if (stick.y < -0.6f && lastStickY >= -0.6f) dirY = 1;
        if (stick.x > 0.6f && lastStickX <= 0.6f) dirX = 1;
        if (stick.x < -0.6f && lastStickX >= -0.6f) dirX = -1;
        lastStickY = stick.y;
        lastStickX = stick.x;

        if (dirY != 0)
        {
            settingsIndex = (settingsIndex + dirY + GameSettings.RowCount) % GameSettings.RowCount;
            SoundManager.Play2D(Sfx.MenuSelect, 0.5f);
        }

        if (dirX != 0) ChangeSetting(settingsIndex, dirX);

        bool confirm = (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame))
                       || AnyPad(p => p.buttonSouth.wasPressedThisFrame);
        bool back = (kb != null && kb.escapeKey.wasPressedThisFrame) || AnyPad(p => p.buttonEast.wasPressedThisFrame || p.startButton.wasPressedThisFrame);

        if (back) CloseSettings();
        else if (confirm)
        {
            if (settingsIndex == GameSettings.RowCount - 1) CloseSettings();
            else if (GameSettings.IsToggle(settingsIndex) || settingsIndex == GameSettings.DifficultyRow) ChangeSetting(settingsIndex, 1);
        }
    }

    void ChangeSetting(int row, int dir)
    {
        if (GameSettings.IsToggle(row))
        {
            GameSettings.SetValue(row, GameSettings.GetValue(row) > 0.5f ? 0f : 1f);
        }
        else if (GameSettings.IsSlider(row))
        {
            GameSettings.SliderRange(row, out float min, out float max);
            float step = row == 2 ? 0.05f : 0.1f;
            GameSettings.SetValue(row, GameSettings.GetValue(row) + dir * step);
        }
        else if (row == GameSettings.DifficultyRow)
        {
            GameSettings.SetValue(row, GameSettings.Difficulty + dir);
        }
        SoundManager.Play2D(Sfx.MenuSelect, 0.5f);
    }

    void DrawSettings(float s)
    {
        GUI.color = new Color(0f, 0f, 0f, 0.8f);
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = Color.white;

        float cy = Screen.height / 2f;
        ShadowLabel(new Rect(0, cy - 330f * s, Screen.width, 100f * s), "INSTELLINGEN", titleStyle);

        Vector2 mousePos = Event.current.mousePosition;
        float rowW = 760f * s, rowH = 50f * s, gap = 8f * s;
        float x = (Screen.width - rowW) / 2f;
        float startY = cy - 230f * s;

        for (int i = 0; i < GameSettings.RowCount; i++)
        {
            Rect row = new Rect(x, startY + i * (rowH + gap), rowW, rowH);
            if (row.Contains(mousePos) && Event.current.type == EventType.MouseMove) settingsIndex = i;
            bool selected = i == settingsIndex;

            GUI.color = selected ? new Color(1f, 0.85f, 0.3f, 0.25f) : new Color(1f, 1f, 1f, 0.06f);
            GUI.DrawTexture(row, Texture2D.whiteTexture);
            GUI.color = selected ? new Color(1f, 0.85f, 0.3f) : Color.white;

            // Laatste rij: Terug-knop
            if (i == GameSettings.RowCount - 1)
            {
                if (GUI.Button(row, selected ? ">  Terug  <" : "Terug", buttonStyle)) CloseSettings();
                GUI.color = Color.white;
                continue;
            }

            ShadowLabel(new Rect(row.x + 20f * s, row.y, rowW * 0.45f, rowH), GameSettings.Label(i), textStyle);
            Rect valueArea = new Rect(row.x + rowW * 0.47f, row.y, rowW * 0.5f, rowH);

            if (GameSettings.IsSlider(i))
            {
                GameSettings.SliderRange(i, out float min, out float max);
                Rect slider = new Rect(valueArea.x, row.center.y - 8f * s, valueArea.width * 0.72f, 16f * s);
                float old = GameSettings.GetValue(i);
                float val = GUI.HorizontalSlider(slider, old, min, max);
                if (!Mathf.Approximately(val, old)) { settingsIndex = i; GameSettings.SetValue(i, val); }
                ShadowLabel(new Rect(slider.xMax + 14f * s, row.y, valueArea.width * 0.25f, rowH), GameSettings.ValueText(i), textStyle);
            }
            else if (GameSettings.IsToggle(i))
            {
                Rect btn = new Rect(valueArea.x, row.y + 8f * s, 140f * s, rowH - 16f * s);
                if (GUI.Button(btn, GameSettings.ValueText(i), buttonStyle))
                {
                    settingsIndex = i;
                    ChangeSetting(i, 1);
                }
            }
            else if (i == GameSettings.DifficultyRow)
            {
                // < Normaal >  (klik op de pijltjes of op de naam)
                Rect left = new Rect(valueArea.x, row.y + 6f * s, 50f * s, rowH - 12f * s);
                Rect mid = new Rect(left.xMax + 6f * s, left.y, 200f * s, left.height);
                Rect right = new Rect(mid.xMax + 6f * s, left.y, 50f * s, left.height);
                if (GUI.Button(left, "<", buttonStyle)) { settingsIndex = i; ChangeSetting(i, -1); }
                if (GUI.Button(mid, GameSettings.ValueText(i), buttonStyle)) { settingsIndex = i; ChangeSetting(i, 1); }
                if (GUI.Button(right, ">", buttonStyle)) { settingsIndex = i; ChangeSetting(i, 1); }
            }
            GUI.color = Color.white;
        }

        ShadowLabel(new Rect(0, startY + GameSettings.RowCount * (rowH + gap) + 16f * s, Screen.width, 30f * s),
            MenuKey("W/S of pijltjes: kiezen    A/D of links/rechts: aanpassen    Escape: terug",
                    "D-pad omhoog/omlaag: kiezen    D-pad links/rechts: aanpassen    Rondje: terug"), smallCenterStyle);
    }

    // ---------- Scherm (HUD) ----------

    // Zet het stuk scherm van een camera om naar GUI-coördinaten
    public static Rect GuiRect(Camera cam)
    {
        Rect r = cam.pixelRect;
        return new Rect(r.x, Screen.height - r.y - r.height, r.width, r.height);
    }

    // ---------- FPS-teller ----------

    private float fpsSmoothed = 60f;
    private float nextFpsText;
    private string fpsText = "";

    void UpdateFps()
    {
        Keyboard kb = Keyboard.current;
        if (kb != null && kb.f3Key.wasPressedThisFrame) GameSettings.ToggleFps();

        float dt = Time.unscaledDeltaTime;
        if (dt > 0f) fpsSmoothed = Mathf.Lerp(fpsSmoothed, 1f / dt, 0.1f);
        if (Time.unscaledTime >= nextFpsText)
        {
            nextFpsText = Time.unscaledTime + 0.25f;   // niet elk frame, anders flikkert het getal
            fpsText = $"{Mathf.RoundToInt(fpsSmoothed)} FPS";
        }
    }

    void DrawFps(float s)
    {
        if (!GameSettings.ShowFps) return;
        Color c = fpsSmoothed >= 50f ? new Color(0.5f, 1f, 0.5f) : fpsSmoothed >= 30f ? new Color(1f, 0.85f, 0.3f) : new Color(1f, 0.4f, 0.35f);
        Rect r = new Rect(6f * s, 4f * s, 92f * s, 26f * s);
        GUI.color = new Color(0f, 0f, 0f, 0.55f);
        GUI.DrawTexture(r, Texture2D.whiteTexture);
        GUI.color = c;
        ShadowLabel(new Rect(r.x + 6f * s, r.y + 1f * s, r.width, r.height), fpsText, smallLeftStyle);
        GUI.color = Color.white;
    }

    void OnGUI()
    {
        float s = Mathf.Max(Screen.height / 1080f, 0.5f);
        EnsureStyles(s);
        DrawGuiMain(s);
        // FPS-teller als laatste tekenen, zodat menu's en HUD er nooit overheen vallen
        if (Event.current.type == EventType.Repaint) DrawFps(s);
    }

    void DrawGuiMain(float s)
    {

        if (State == GameState.Menu)
        {
            if (settingsOpen) DrawSettings(s);
            else if (extraScreen == ExtraScreen.Achievements) DrawAchievements(s);
            else if (extraScreen == ExtraScreen.Shop) DrawShop(s);
            else if (extraScreen == ExtraScreen.Loadout) DrawLoadout(s);
            else DrawMenu(s);
            DrawAchievementPopup(s);
            return;
        }

        if (player1 != null && player1.isActiveAndEnabled) DrawPlayerHud(player1, s);
        if (player2 != null && player2.isActiveAndEnabled) DrawPlayerHud(player2, s);

        DrawSharedHud(s);

        // Scoreboard zolang Tab / Share ingedrukt is
        if (State == GameState.Playing)
        {
            if (player1 != null && player1.isActiveAndEnabled && player1.Controls != null && player1.Controls.OverviewHeld) DrawScoreboardInView(player1, s);
            if (player2 != null && player2.isActiveAndEnabled && player2.Controls != null && player2.Controls.OverviewHeld) DrawScoreboardInView(player2, s);
        }

        if (State == GameState.GameOver) DrawGameOver(s);
        if (State == GameState.Paused)
        {
            if (settingsOpen) DrawSettings(s);
            else DrawMenu(s);
        }
        DrawAchievementPopup(s);
    }

    void DrawPlayerHud(PlayerMovement p, float s)
    {
        Camera cam = p.PlayerCamera;
        if (cam == null) return;

        Rect r = GuiRect(cam);
        Health h = p.Health;
        float m = 24f * s;

        // Rood flitsen als je geraakt wordt
        if (h != null && !p.IsDown)
        {
            float since = Time.time - h.LastDamageTime;
            if (since < 0.3f)
            {
                GUI.color = new Color(1f, 0f, 0f, 0.35f * (1f - since / 0.3f));
                GUI.DrawTexture(r, Texture2D.whiteTexture);
                GUI.color = Color.white;
            }
        }

        // Rode rand als je bijna dood bent
        if (h != null && !p.IsDown)
        {
            float lifePct = Mathf.Clamp01(h.CurrentHealth / h.maxHealth);
            if (lifePct < 0.3f)
            {
                float pulse = 0.18f + 0.12f * Mathf.Sin(Time.time * 6f);
                float edge = 70f * s;
                GUI.color = new Color(0.8f, 0f, 0f, pulse * (1f - lifePct / 0.3f) + 0.08f);
                GUI.DrawTexture(new Rect(r.x, r.y, r.width, edge), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(r.x, r.yMax - edge, r.width, edge), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(r.x, r.y, edge, r.height), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(r.xMax - edge, r.y, edge, r.height), Texture2D.whiteTexture);
                GUI.color = Color.white;
            }
        }

        // ---------- Linksboven: golf en vijanden ----------
        if (waveSpawner != null)
        {
            GUI.color = new Color(1f, 0.35f, 0.3f);
            float fpsShift = GameSettings.ShowFps && r.y < 1f ? 22f * s : 0f;
            ShadowLabel(new Rect(r.x + m, r.y + 14f * s + fpsShift, 300f * s, 54f * s), $"GOLF {waveSpawner.CurrentWave}", hudBigStyle);
            GUI.color = new Color(1f, 1f, 1f, 0.85f);
            ShadowLabel(new Rect(r.x + m, r.y + 66f * s + fpsShift, 300f * s, 28f * s), $"Vijanden over: {waveSpawner.CountAlive()}", textStyle);
            float extraY = r.y + 94f * s + fpsShift;
            if (waveSpawner.CurrentSpecial != SpecialRound.Geen)
            {
                // Knipperend label zolang de speciale ronde bezig is
                float blink = 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 5f);
                GUI.color = new Color(1f, 0.82f, 0.25f, blink);
                ShadowLabel(new Rect(r.x + m, extraY, 400f * s, 28f * s), WaveSpawner.SpecialName(waveSpawner.CurrentSpecial), textStyle);
                extraY += 28f * s;
            }
            GUI.color = new Color(1f, 1f, 1f, 0.55f);
            ShadowLabel(new Rect(r.x + m, extraY, 400f * s, 24f * s), $"{KeyName(p, "Tab", "Share")}: scoreboard", smallLeftStyle);
            GUI.color = Color.white;
        }

        // ---------- Linksonder: punten, naam, perks en levens in één blok ----------
        float pw = Mathf.Min(400f * s, r.width * 0.45f), ph = 150f * s;
        Rect panel = new Rect(r.x + m, r.yMax - m - ph, pw, ph);
        GUI.color = new Color(0f, 0f, 0f, 0.45f);
        GUI.DrawTexture(panel, Texture2D.whiteTexture);
        GUI.color = Color.white;
        float pad = 12f * s;

        // Punten (groot en goud) + wat er net bij kwam of af ging
        GUI.color = new Color(1f, 0.82f, 0.25f);
        ShadowLabel(new Rect(panel.x + pad, panel.y + 4f * s, 110f * s, 24f * s), "PUNTEN", smallLeftStyle);
        ShadowLabel(new Rect(panel.x + pad, panel.y + 20f * s, pw * 0.6f, 46f * s), FormatPoints(Points), hudBigStyle);
        GUI.color = Color.white;
        if (Time.unscaledTime < pointsChangeUntil && pointsChange != 0)
        {
            float a = Mathf.Clamp01((pointsChangeUntil - Time.unscaledTime) / 0.5f);
            GUI.color = pointsChange > 0 ? new Color(0.45f, 1f, 0.5f, a) : new Color(1f, 0.45f, 0.4f, a);
            ShadowLabel(new Rect(panel.x + pw * 0.55f, panel.y + 26f * s, pw * 0.42f, 40f * s),
                (pointsChange > 0 ? "+" : "") + FormatPoints(pointsChange), centerStyle);
            GUI.color = Color.white;
        }

        // Naam in je skin-kleur, perks ernaast
        GUI.color = p.BodyColor;
        ShadowLabel(new Rect(panel.x + pad, panel.y + 68f * s, 160f * s, 28f * s), p.playerName, textStyle);
        GUI.color = Color.white;
        if (p.Perks != null)
        {
            float px = panel.x + pad + 140f * s;
            foreach (PerkType perk in p.Perks.Owned)
            {
                Rect box = new Rect(px, panel.y + 70f * s, 24f * s, 24f * s);
                GUI.color = PerkStation.PerkColor(perk);
                GUI.DrawTexture(box, Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.Label(box, PerkStation.PerkName(perk).Substring(0, 1), perkLetterStyle);
                px += 28f * s;
            }
        }

        // Levensbalk (groot, met getal erin)
        if (h != null)
        {
            float pct = Mathf.Clamp01(h.CurrentHealth / h.maxHealth);
            Rect bg = new Rect(panel.x + pad, panel.yMax - pad - 40f * s, pw - pad * 2f, 40f * s);
            GUI.color = new Color(0f, 0f, 0f, 0.7f);
            GUI.DrawTexture(bg, Texture2D.whiteTexture);
            GUI.color = Color.Lerp(new Color(0.9f, 0.15f, 0.15f), new Color(0.25f, 0.85f, 0.3f), pct);
            GUI.DrawTexture(new Rect(bg.x + 3f * s, bg.y + 3f * s, (bg.width - 6f * s) * pct, bg.height - 6f * s), Texture2D.whiteTexture);
            GUI.color = Color.white;
            ShadowLabel(new Rect(bg.x + 10f * s, bg.y, 60f * s, bg.height), "HP", textStyle);
            ShadowLabel(bg, $"{Mathf.CeilToInt(h.CurrentHealth)} / {Mathf.CeilToInt(h.maxHealth)}", centerStyle);
        }

        // Munitie rechtsonder
        Gun gun = p.GetComponentInChildren<Gun>();
        if (gun != null)
        {
            string reserve = gun.infiniteReserve || PowerUps.InfiniteAmmo ? "∞" : gun.ReserveAmmo.ToString();
            bool empty = !gun.IsReloading && !PowerUps.InfiniteAmmo && gun.CurrentAmmo == 0 && !gun.HasReserve;
            string ammo = gun.IsReloading ? "Herladen..." : PowerUps.InfiniteAmmo ? "∞" : empty ? "LEEG" : $"{gun.CurrentAmmo} / {gun.MagazineSize}";

            // Welke wapens je hebt (het huidige tussen > <)
            string weapons = "";
            for (int i = 0; i < gun.WeaponCount; i++)
            {
                string n = gun.GetWeaponName(i);
                weapons += (i == gun.CurrentIndex ? $">{n}<" : n) + "   ";
            }
            ShadowLabel(new Rect(r.xMax - m - 500f * s, r.yMax - m - 115f * s, 500f * s, 30f * s), weapons.TrimEnd(), rightSmallStyle);
            if (empty) GUI.color = new Color(1f, 0.35f, 0.3f);
            ShadowLabel(new Rect(r.xMax - m - 400f * s, r.yMax - m - 80f * s, 400f * s, 50f * s), ammo, rightStyle);
            GUI.color = Color.white;
            ShadowLabel(new Rect(r.xMax - m - 400f * s, r.yMax - m - 30f * s, 400f * s, 30f * s), $"Granaten: {gun.Grenades}    Reserve: {reserve}", rightSmallStyle);

            if (!gun.IsReloading && gun.CurrentAmmo == 0 && !p.IsDown)
            {
                string msg = gun.HasReserve
                    ? $"Druk {KeyName(p, "R", "Vierkant")} om te herladen"
                    : $"Geen munitie meer! Wissel van wapen ({KeyName(p, "Q", "R1")}) of zoek een gele munitiekist";
                ShadowLabel(new Rect(r.x, r.center.y + 70f * s, r.width, 32f * s), msg, smallCenterStyle);
            }
        }

        // Neer / af / reviven
        if (p.IsOut)
        {
            // Je kijkt mee met je teamgenoot (SpectatorCam); bovenin een balk met uitleg
            SpectatorCam spec = p.GetComponent<SpectatorCam>();
            string watching = spec != null && spec.Target != null ? $"Je kijkt mee met {spec.Target.playerName}" : "Je bent af";
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(new Rect(r.x, r.y + 60f * s, r.width, 76f * s), Texture2D.whiteTexture);
            GUI.color = Color.white;
            ShadowLabel(new Rect(r.x, r.y + 62f * s, r.width, 40f * s), watching, centerStyle);
            ShadowLabel(new Rect(r.x, r.y + 100f * s, r.width, 30f * s),
                $"Overleeft hij deze golf, dan kom je terug. Ping gevaar met {KeyName(p, "F", "D-pad omhoog")}!", smallCenterStyle);
        }
        else if (p.IsDown && p.SelfReviving)
        {
            ShadowLabel(new Rect(r.x, r.center.y - 150f * s, r.width, 44f * s), "Je bent neer!", centerStyle);
            ShadowLabel(new Rect(r.x, r.center.y - 108f * s, r.width, 32f * s),
                $"Snel Oprapen: je staat over {Mathf.CeilToInt(p.SelfReviveLeft)} s zelf weer op", smallCenterStyle);
        }
        else if (p.IsDown)
        {
            ShadowLabel(new Rect(r.x, r.center.y - 150f * s, r.width, 44f * s), "Je bent neer!", centerStyle);
            if (PlayerCount > 1)
            {
                ShadowLabel(new Rect(r.x, r.center.y - 108f * s, r.width, 32f * s),
                    $"Schiet met je pistool! Je teamgenoot kan je oprapen: nog {Mathf.CeilToInt(p.BleedOutLeft)} s", smallCenterStyle);
                float pct = Mathf.Clamp01(p.BleedOutLeft / Mathf.Max(1f, p.bleedOutTime));
                Rect bar = new Rect(r.center.x - 150f * s, r.center.y - 72f * s, 300f * s, 12f * s);
                GUI.color = new Color(0f, 0f, 0f, 0.6f);
                GUI.DrawTexture(bar, Texture2D.whiteTexture);
                GUI.color = new Color(1f, 0.25f, 0.2f);
                GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * pct, bar.height), Texture2D.whiteTexture);
                GUI.color = Color.white;
            }
        }
        else if (p.ReviveTarget != null)
        {
            if (p.ReviveProgress > 0f)
            {
                Rect bar = new Rect(r.center.x - 150f * s, r.center.y + 70f * s, 300f * s, 18f * s);
                GUI.color = new Color(0f, 0f, 0f, 0.6f);
                GUI.DrawTexture(bar, Texture2D.whiteTexture);
                GUI.color = new Color(0.3f, 0.8f, 1f);
                GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * p.ReviveProgress, bar.height), Texture2D.whiteTexture);
                GUI.color = Color.white;
                ShadowLabel(new Rect(r.x, bar.y - 36f * s, r.width, 32f * s), $"{p.ReviveTarget.playerName} oprapen...", smallCenterStyle);
            }
            else
            {
                ShadowLabel(new Rect(r.x, r.center.y + 70f * s, r.width, 32f * s),
                    $"Houd {KeyName(p, "E", "Driehoek")} ingedrukt om {p.ReviveTarget.playerName} op te rapen", smallCenterStyle);
            }
        }

        // Wapenkast
        if (!p.IsDown && p.ReviveTarget == null && p.NearbyStation != null && p.NearbyStation.Visible)
        {
            string prompt = p.NearbyStation.GetPrompt(p, out bool affordable);
            if (!string.IsNullOrEmpty(prompt))
            {
                GUI.color = affordable ? Color.white : new Color(1f, 0.55f, 0.5f);
                string text = prompt.StartsWith("(") || prompt.StartsWith("je ") ? prompt : $"Druk {KeyName(p, "E", "Driehoek")}: {prompt}";
                ShadowLabel(new Rect(r.x, r.center.y + 110f * s, r.width, 32f * s), text, smallCenterStyle);
                GUI.color = Color.white;
            }
        }

        // Anti-kampeer-waarschuwing
        if (!p.IsDown && p.Camp != null && !string.IsNullOrEmpty(p.Camp.WarningText))
        {
            GUI.color = new Color(1f, 0.35f, 0.3f);
            ShadowLabel(new Rect(r.x, r.center.y - 240f * s, r.width, 80f * s), p.Camp.WarningText, centerStyle);
            GUI.color = Color.white;
        }

        // Kort bericht (gekocht, golf overleefd...)
        if (p.HasMessage)
        {
            GUI.color = new Color(1f, 0.9f, 0.4f);
            ShadowLabel(new Rect(r.x, r.center.y - 150f * s, r.width, 40f * s), p.Message, centerStyle);
            GUI.color = Color.white;
        }
    }

    void DrawSharedHud(float s)
    {
        // Score klein bovenin (punten, golf en levens staan per speler in beeld)
        GUI.color = new Color(1f, 1f, 1f, 0.7f);
        ShadowLabel(new Rect(0f, 10f * s, Screen.width, 30f * s), $"Score: {Score}", smallCenterStyle);
        GUI.color = Color.white;

        // Actieve power-ups met hoeveel tijd ze nog duren
        string active = "";
        if (PowerUps.DoublePoints) active += $"DUBBELE PUNTEN {Mathf.CeilToInt(PowerUps.DoublePointsUntil - Time.time)}s      ";
        if (PowerUps.InfiniteAmmo) active += $"ONEINDIG MUNITIE {Mathf.CeilToInt(PowerUps.InfiniteAmmoUntil - Time.time)}s";
        if (active.Length > 0)
        {
            GUI.color = new Color(1f, 0.85f, 0.3f);
            ShadowLabel(new Rect(0f, 118f * s, Screen.width, 30f * s), active.Trim(), smallCenterStyle);
            GUI.color = Color.white;
        }

        // Bliksemflits bij onweer
        float sinceBolt = Time.time - WeatherSystem.LastFlashTime;
        if (sinceBolt < 0.35f)
        {
            GUI.color = new Color(0.85f, 0.9f, 1f, 0.35f * WeatherSystem.LastFlashStrength * (1f - sinceBolt / 0.35f));
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        // Witte flits bij de bom
        float sinceNuke = Time.time - PowerUps.LastFlashTime;
        if (sinceNuke < 0.8f)
        {
            GUI.color = new Color(1f, 1f, 1f, 0.8f * (1f - sinceNuke / 0.8f));
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        // Levensbalk van de eindbaas
        if (waveSpawner != null && waveSpawner.CurrentBoss != null)
        {
            Health bh = waveSpawner.CurrentBoss.GetComponent<Health>();
            if (bh != null && !bh.IsDead)
            {
                float pct = Mathf.Clamp01(bh.CurrentHealth / bh.maxHealth);
                Rect bar = new Rect(Screen.width * 0.25f, 86f * s, Screen.width * 0.5f, 24f * s);
                ShadowLabel(new Rect(0f, 52f * s, Screen.width, 32f * s), "EINDBAAS", centerStyle);
                GUI.color = new Color(0f, 0f, 0f, 0.7f);
                GUI.DrawTexture(bar, Texture2D.whiteTexture);
                GUI.color = new Color(0.75f, 0.2f, 0.9f);
                GUI.DrawTexture(new Rect(bar.x + 3f * s, bar.y + 3f * s, (bar.width - 6f * s) * pct, bar.height - 6f * s), Texture2D.whiteTexture);
                GUI.color = Color.white;
                ShadowLabel(bar, $"{Mathf.CeilToInt(bh.CurrentHealth)} / {Mathf.CeilToInt(bh.maxHealth)}", smallCenterStyle);
            }
        }

        if (waveSpawner != null && waveSpawner.WaitingForNextWave && State == GameState.Playing)
        {
            ShadowLabel(new Rect(0f, Screen.height * 0.2f, Screen.width, 50f * s),
                $"Golf {waveSpawner.CurrentWave + 1} begint over {Mathf.CeilToInt(waveSpawner.NextWaveCountdown)}...", centerStyle);
        }
    }

    void DrawGameOver(float s)
    {
        GUI.color = new Color(0f, 0f, 0f, 0.75f);
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = Color.white;

        float cy = Screen.height / 2f;
        int wave = waveSpawner != null ? waveSpawner.CurrentWave : 0;
        ShadowLabel(new Rect(0, cy - 330f * s, Screen.width, 80f * s), "GAME OVER", bigStyle);
        ShadowLabel(new Rect(0, cy - 250f * s, Screen.width, 40f * s), $"Score: {Score}   -   Golf {wave} gehaald", centerStyle);

        if (NewHighscore)
        {
            GUI.color = new Color(1f, 0.85f, 0.3f);
            ShadowLabel(new Rect(0, cy - 205f * s, Screen.width, 36f * s), "NIEUWE HIGHSCORE!", centerStyle);
            GUI.color = Color.white;
        }

        float w = Mathf.Min(Screen.width * 0.85f, 1150f * s);
        DrawScoreTable(new Rect((Screen.width - w) / 2f, cy - 165f * s, w, 300f * s), s);

        // Wie was de beste speler? (alleen in co-op)
        string mvp = BestPlayerText();
        if (!string.IsNullOrEmpty(mvp))
        {
            GUI.color = new Color(1f, 0.85f, 0.3f);
            ShadowLabel(new Rect(0, cy + 140f * s, Screen.width, 30f * s), mvp, smallCenterStyle);
            GUI.color = Color.white;
        }

        // Knoppen (klikken met de muis, of R / M, of Options / Share op de controller)
        float bw = 300f * s, bh = 54f * s, gapB = 20f * s;
        Rect again = new Rect(Screen.width / 2f - bw - gapB / 2f, cy + 176f * s, bw, bh);
        Rect menu = new Rect(Screen.width / 2f + gapB / 2f, cy + 176f * s, bw, bh);
        GUI.color = new Color(0.55f, 1f, 0.55f);
        if (GUI.Button(again, MenuKey("Opnieuw spelen (R)", "Opnieuw (Options)"), buttonStyle)) Restart();
        GUI.color = Color.white;
        if (GUI.Button(menu, MenuKey("Naar het menu (M)", "Menu (Share)"), buttonStyle)) BackToMenu();
        GUI.color = new Color(1f, 0.85f, 0.3f);
        ShadowLabel(new Rect(0, cy + 246f * s, Screen.width, 34f * s),
            $"+{CoinsThisGame} munten voor de gehaalde golven  -  totaal: {Achievements.Coins} (Winkel in het hoofdmenu)", smallCenterStyle);
        GUI.color = Color.white;
    }

    // ---------- Scoreboard ----------

    static string FormatTime(float seconds)
    {
        int t = Mathf.FloorToInt(seconds);
        return $"{t / 60}:{t % 60:00}";
    }

    // "Beste speler: Speler 1 (34 kills)" in co-op; leeg in solo
    string BestPlayerText()
    {
        if (PlayerCount < 2 || player1 == null || player2 == null || player1.Stats == null || player2.Stats == null) return "";
        int Rate(PlayerStats st) => st.Kills * 100 + st.Headshots * 50 + st.Revives * 300 + Mathf.RoundToInt(st.DamageDone * 0.1f) - st.Downs * 150;
        int a = Rate(player1.Stats), b = Rate(player2.Stats);
        if (a == b) return "Gelijkspel! Jullie waren allebei even goed";
        PlayerMovement best = a > b ? player1 : player2;
        return $"Beste speler: {best.playerName}  ({best.Stats.Kills} kills, {best.Stats.Revives}x teamgenoot opgeraapt)";
    }

    void DrawScoreboardInView(PlayerMovement p, float s)
    {
        if (p.PlayerCamera == null) return;
        Rect view = GuiRect(p.PlayerCamera);
        float w = Mathf.Min(view.width * 0.92f, 1100f * s);
        Rect r = new Rect(view.center.x - w / 2f, view.center.y - 190f * s, w, 380f * s);
        DrawScoreTable(r, s);
    }

    // Tabel met per speler de statistieken, plus team-score en highscore
    void DrawScoreTable(Rect r, float s)
    {
        GUI.color = new Color(0f, 0f, 0f, 0.7f);
        GUI.DrawTexture(r, Texture2D.whiteTexture);
        GUI.color = Color.white;

        string[] headers = { "Speler", "Kills", "Headshots", "Mes", "Schade", "Opgeraapt", "Neer", "Verdiend", "Uitgegeven" };
        float[] widths = { 0.16f, 0.08f, 0.12f, 0.07f, 0.1f, 0.12f, 0.07f, 0.13f, 0.15f };
        float rowH = 36f * s;
        float y = r.y + 14f * s;
        float pad = 12f * s;
        float inner = r.width - pad * 2f;

        ShadowLabel(new Rect(r.x, y, r.width, rowH), "SCOREBOARD", centerStyle);
        y += rowH + 6f * s;

        // Kopjes
        GUI.color = new Color(1f, 0.85f, 0.3f);
        float x = r.x + pad;
        for (int c = 0; c < headers.Length; c++)
        {
            GUI.Label(new Rect(x, y, inner * widths[c], rowH), headers[c], c == 0 ? textStyle : scoreCellStyle);
            x += inner * widths[c];
        }
        GUI.color = Color.white;
        y += rowH;

        // Een rij per speler
        foreach (PlayerMovement p in new[] { player1, player2 })
        {
            if (p == null || !p.isActiveAndEnabled || p.Stats == null) continue;
            PlayerStats st = p.Stats;
            string[] cells =
            {
                p.playerName, st.Kills.ToString(), st.Headshots.ToString(), st.KnifeKills.ToString(),
                FormatPoints(Mathf.RoundToInt(st.DamageDone)), st.Revives.ToString(), st.Downs.ToString(), st.PointsEarned.ToString(), st.PointsSpent.ToString()
            };

            GUI.color = new Color(p.BodyColor.r, p.BodyColor.g, p.BodyColor.b, 0.25f);
            GUI.DrawTexture(new Rect(r.x + pad * 0.5f, y + 2f * s, r.width - pad, rowH - 4f * s), Texture2D.whiteTexture);
            GUI.color = Color.white;

            x = r.x + pad;
            for (int c = 0; c < cells.Length; c++)
            {
                ShadowLabel(new Rect(x, y, inner * widths[c], rowH), cells[c], c == 0 ? textStyle : scoreCellStyle);
                x += inner * widths[c];
            }
            y += rowH;
        }

        // Team en highscore
        y += 12f * s;
        int wave = waveSpawner != null ? waveSpawner.CurrentWave : 0;
        ShadowLabel(new Rect(r.x, y, r.width, rowH),
            $"Team:  golf {wave}   -   score {Score}   -   {FormatPoints(Points)} punten   -   tijd {FormatTime(PlayTime)}   -   {GameSettings.DifficultyName}", smallCenterStyle);
        y += rowH;
        GUI.color = new Color(1f, 1f, 1f, 0.75f);
        ShadowLabel(new Rect(r.x, y, r.width, rowH), $"Highscore: golf {PlayerStats.BestWave}  ({PlayerStats.BestScore} score)", smallCenterStyle);
        GUI.color = Color.white;
    }

    void DrawMenu(float s)
    {
        GUI.color = new Color(0f, 0f, 0f, 0.75f);
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = Color.white;

        float cy = Screen.height / 2f;
        ShadowLabel(new Rect(0, cy - 320f * s, Screen.width, 100f * s), State == GameState.Paused ? "GEPAUZEERD" : gameTitle, titleStyle);

        Vector2 mousePos = Event.current.mousePosition;
        bool mouseMoved = Event.current.type == EventType.Repaint && (mousePos - lastMousePos).sqrMagnitude > 1f;

        if (State == GameState.Menu)
        {
            GUI.color = new Color(1f, 1f, 1f, 0.7f);
            ShadowLabel(new Rect(0, cy - 212f * s, Screen.width, 30f * s), $"Moeilijkheid: {GameSettings.DifficultyName}  (aanpassen in Instellingen)", smallCenterStyle);
            GUI.color = Color.white;
        }

        float bw = 560f * s, bh = 56f * s, gap = 10f * s;
        float startY = cy - 160f * s;

        for (int i = 0; i < MenuItems.Length; i++)
        {
            Rect br = new Rect((Screen.width - bw) / 2f, startY + i * (bh + gap), bw, bh);
            bool disabled = State == GameState.Menu
                            && ((MenuItems[i] == "Start - 2 spelers (co-op)" && !CoopAvailable) || MenuItems[i] == "Spelen in VR (komt later)");

            if (mouseMoved && br.Contains(mousePos)) menuIndex = i;

            Color c = i == menuIndex ? new Color(1f, 0.85f, 0.3f) : Color.white;
            if (disabled) c.a = 0.45f;
            GUI.color = c;

            string label = i == menuIndex ? $">  {MenuItems[i]}  <" : MenuItems[i];
            if (GUI.Button(br, label, buttonStyle))
            {
                menuIndex = i;
                ActivateMenuItem(i);
            }
            GUI.color = Color.white;
        }

        if (Event.current.type == EventType.Repaint) lastMousePos = mousePos;

        float infoY = startY + MenuItems.Length * (bh + gap) + 10f * s;
        string message = menuMessage;
        if (string.IsNullOrEmpty(message) && State == GameState.Menu && !CoopAvailable)
        {
            message = player2 == null ? "Co-op: maak eerst een Player2 aan" : "Co-op: sluit een PlayStation-controller aan voor speler 2";
        }
        if (!string.IsNullOrEmpty(message))
        {
            GUI.color = new Color(1f, 0.85f, 0.3f);
            ShadowLabel(new Rect(0, infoY, Screen.width, 32f * s), message, smallCenterStyle);
            GUI.color = Color.white;
        }

    }

    // ---------- Hulpfuncties ----------

    // Knop voor een speler: alleen toetsenbord OF alleen controller, afhankelijk van wat hij gebruikt
    static string KeyName(PlayerMovement p, string keyboardKey, string padKey)
    {
        if (p.Controls == null) return keyboardKey;
        return p.Controls.Key(keyboardKey, padKey);
    }

    // Knop in de menu's: wat er het laatst gebruikt is (toetsenbord/muis of controller)
    static string MenuKey(string keyboardKey, string padKey)
    {
        return PlayerInputSource.UsingGamepad ? padKey : keyboardKey;
    }

    static void ShadowLabel(Rect r, string text, GUIStyle style)
    {
        Color original = style.normal.textColor;
        Color guiColor = GUI.color;
        style.normal.textColor = new Color(0f, 0f, 0f, 0.8f * guiColor.a);
        GUI.color = Color.white;
        GUI.Label(new Rect(r.x + 2f, r.y + 2f, r.width, r.height), text, style);
        style.normal.textColor = original;
        GUI.color = guiColor;
        GUI.Label(r, text, style);
    }

    void EnsureStyles(float s)
    {
        if (titleStyle != null && Mathf.Approximately(s, styleScale)) return;
        styleScale = s;

        textStyle = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(22 * s), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
        textStyle.normal.textColor = Color.white;

        centerStyle = new GUIStyle(textStyle) { fontSize = Mathf.RoundToInt(30 * s), alignment = TextAnchor.MiddleCenter };
        smallCenterStyle = new GUIStyle(textStyle) { fontSize = Mathf.RoundToInt(20 * s), alignment = TextAnchor.MiddleCenter };
        rightStyle = new GUIStyle(textStyle) { fontSize = Mathf.RoundToInt(38 * s), alignment = TextAnchor.MiddleRight };
        rightSmallStyle = new GUIStyle(textStyle) { fontSize = Mathf.RoundToInt(20 * s), alignment = TextAnchor.MiddleRight };

        bigStyle = new GUIStyle(centerStyle) { fontSize = Mathf.RoundToInt(72 * s) };
        bigStyle.normal.textColor = new Color(1f, 0.3f, 0.3f);

        titleStyle = new GUIStyle(centerStyle) { fontSize = Mathf.RoundToInt(80 * s) };
        titleStyle.normal.textColor = new Color(1f, 0.85f, 0.3f);

        hudBigStyle = new GUIStyle(textStyle) { fontSize = Mathf.RoundToInt(40 * s) };
        smallLeftStyle = new GUIStyle(textStyle) { fontSize = Mathf.RoundToInt(17 * s), fontStyle = FontStyle.Normal };
        scoreCellStyle = new GUIStyle(textStyle) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(20 * s) };

        perkLetterStyle = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(18 * s), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        perkLetterStyle.normal.textColor = new Color(0.1f, 0.1f, 0.1f);

        buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = Mathf.RoundToInt(26 * s), fontStyle = FontStyle.Bold };
    }
}
