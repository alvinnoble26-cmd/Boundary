using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public sealed partial class BoundaryHUD
{
    private Camera objectiveCamera;
    private Text actionLabel, respawnLabel, tutorialPrompt, tutorialTelemetry;
    private CircleGraphic starActionFace;
    private ControlLayoutSettings.ControlEntry starLayout;
    private Vector2 starViewport;
    private enum TutorialMovement { Look, Move, Jump, Dash, Learned }
    private TutorialMovement tutorialMovement;
    private RectTransform tutorialOverlay, tutorialMoveControl, tutorialJumpControl, tutorialExitControl;
    private TutorialSpotlight tutorialSpotlight;
    private PlayerMovement tutorialFighter;
    private DashAbility tutorialDash;
    private Quaternion tutorialLookStart;
    private Vector3 tutorialMoveStart;
    private bool tutorialHasLookStart, lessonFinished, firstIgnitionAlreadyOwned;
    private uint tutorialJumpCount;
    private RectTransform starReferenceControl;
    private Canvas starReferenceCanvas;
    private ColiseumTouchArc starReferenceSector;
    private int lastRespawnNumber;
    private PlayerAbilities starKit;
    private bool heldPose;
    private StarShotFeedback shotFeedback;

    internal static void StarReleased(Component source)
    {
        var hud = activeInstance;
        if (!source || !hud || !hud.localState || !hud.localState.isOwner || hud.localState.IsCpu ||
            hud.localState.transform != source.transform || !hud.match || hud.localState.Respawning) return;
        var stars = hud.match.Stars;
        if (!stars.active || stars.energized) return;
        hud.shotFeedback.Released(hud.match.Side(hud.localState), stars, hud.match.NetworkTime);
        hud.DisplayHint("Star released", null);
    }
    private double grabReadyAt;
    private float swordClashUntil;
    internal static void ShowSwordClash()
    {
        if (activeInstance) activeInstance.swordClashUntil = Time.unscaledTime + 1;
    }

    private Text actionHint, hintSymbol;
    private float hintAt, tutorialStepAt;
    private RectTransform hintControl;
    private Text demonstration;
    private static bool DesktopLesson => !Application.isMobilePlatform && Keyboard.current != null;

    // Ability events and the HUD share an owner root. Reject remote and CPU presentations.
    internal static void ActionHint(Component source, string message, RectTransform control = null)
    {
        var hud = activeInstance;
        if (!source || !hud || !hud.localState || !hud.localState.isOwner || hud.localState.IsCpu ||
            hud.localState.transform != source.transform || !ColiseumMap.Selected) return;
        if (!string.IsNullOrEmpty(message) && (!hud.actionHint || hud.actionHint.text != message ||
            Time.unscaledTime - hud.hintAt >= 1f))
            SfxManager.Cue(message == "Aim at a reachable surface" ? Fx.Miss : Fx.Reject, .31f);
        hud.DisplayHint(message, control);
    }

    private void DisplayHint(string message, RectTransform control)
    {
        if (message == null)
        {
            if (actionHint) actionHint.gameObject.SetActive(false);
            if (hintSymbol) hintSymbol.gameObject.SetActive(false);
            return;
        }
        if (actionHint && actionHint.text == message && Time.unscaledTime - hintAt < 1f) return;
        if (!actionHint)
        {
            actionHint = CreateText(safeAreaRoot, "", 23, TextAnchor.MiddleCenter, Color.white);
            actionHint.name = "Action feedback";
            SetRect(actionHint.rectTransform, Vector2.one * .5f, new Vector2(0, -64), new Vector2(530, 48));
            hintSymbol = CreateText(safeAreaRoot, "!", 32, TextAnchor.MiddleCenter, Color.white);
            hintSymbol.name = "Control feedback";
            SetRect(hintSymbol.rectTransform, Vector2.one * .5f, Vector2.zero, new Vector2(43, 43));
            actionHint.gameObject.AddComponent<Outline>().effectColor = Color.black;
            hintSymbol.gameObject.AddComponent<Outline>().effectColor = Color.black;
        }
        actionHint.text = message;
        actionHint.gameObject.SetActive(true);
        hintControl = control;
        hintAt = Time.unscaledTime;
        UpdateActionHint();
    }

    private void UpdateActionHint()
    {
        if (!actionHint || !actionHint.gameObject.activeSelf) return;
        float age = Time.unscaledTime - hintAt;
        if (!match || !localState || localState.Respawning || age >= .95f || match.Stars.energized ||
            match.TutorialStep == BoundaryMatchController.StarLesson.Complete)
        {
            DisplayHint(null, null);
            return;
        }
        float alpha = EZTheme.MotionEnabled ? Mathf.Clamp01((.95f - age) * 5f) : 1f;
        actionHint.color = new Color(1f, .96f, .78f, alpha);
        hintSymbol.gameObject.SetActive(hintControl && hintControl.gameObject.activeInHierarchy);
        if (!hintSymbol.gameObject.activeSelf) return;
        var safe = (RectTransform)safeAreaRoot;
        var corner = hintControl.TransformPoint(hintControl.rect.max);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(safe,
            RectTransformUtility.WorldToScreenPoint(null, corner), null, out var local);
        Vector2 half = safe.rect.size * .5f - Vector2.one * 24;
        hintSymbol.rectTransform.anchoredPosition = Vector2.Min(half, Vector2.Max(-half, local - safe.rect.center));
        hintSymbol.color = new Color(1f, .82f, .28f, alpha);
    }

    private int lastObjectiveScore = -1;
    private Text ballMarker, shipMarker;
    private RectTransform ballChevron, shipChevron;
    private int ballMeters=-1, shipMeters=-1;

    private Text Marker(bool ball)
    {
        var color=ball ? new Color(1,.88f,.34f) : new Color(.34f,.96f,1);
        var text=CreateText(safeAreaRoot,ball ? "Star" : "Dyson",22,TextAnchor.MiddleCenter,color);
        text.name=ball ? "Star distance" : "Dyson distance";
        SetRect(text.rectTransform,Vector2.one*.5f,Vector2.zero,new Vector2(150,32));
        var shadow=text.gameObject.AddComponent<Outline>();
        shadow.effectColor=new Color(.015f,.02f,.05f,.98f);
        shadow.effectDistance=new Vector2(1.6f,-1.6f);
        var icon=new GameObject(ball ? "Star icon" : "Ring icon",typeof(RectTransform),typeof(CanvasRenderer));
        icon.transform.SetParent(text.transform,false);
        var glyph=icon.AddComponent<StarObjectiveGlyph>();
        glyph.star=ball; glyph.color=color; glyph.raycastTarget=false;
        SetRect((RectTransform)icon.transform,Vector2.one*.5f,new Vector2(0,21),new Vector2(21,21));
        var chevron = CreateRect(text.transform, "Edge direction");
        SetRect(chevron, Vector2.one * .5f, new Vector2(0f, 22f), new Vector2(24f, 24f));
        for (int side = -1; side <= 1; side += 2)
        {
            var arm = CreateImage(chevron, "Chevron arm", color);
            arm.raycastTarget = false;
            SetRect(arm.rectTransform, Vector2.one * .5f, new Vector2(4f * side, 0f), new Vector2(12f, 3f));
            arm.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -40f * side);
        }
        chevron.gameObject.SetActive(false);
        if (ball) ballChevron = chevron;
        else shipChevron = chevron;
        return text;
    }

    private Vector2 PlaceMarker(Text label,Vector3 world,bool ball)
    {
        Vector3 viewport=objectiveCamera.WorldToViewportPoint(world);
        var safeTransform=(RectTransform)safeAreaRoot;
        Rect safe=safeTransform.rect;
        Vector3 pixel=objectiveCamera.WorldToScreenPoint(world);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(safeTransform,pixel,null,out var projected);
        var chevron = ball ? ballChevron : shipChevron;
        bool offScreen = TryObjectiveEdge(viewport, safe.size,
            new Vector2(objectiveCamera.pixelWidth, objectiveCamera.pixelHeight), 72f,
            out var direction, out var edge);
        if (chevron.gameObject.activeSelf != offScreen)
        {
            chevron.gameObject.SetActive(offScreen);
            label.transform.GetChild(0).gameObject.SetActive(!offScreen);
        }
        if (offScreen)
            chevron.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg - 90f);

        Vector2 offset = projected - safe.center;
        Vector2 inset = Vector2.Max(Vector2.one, safe.size * .5f - new Vector2(76f, 65f));
        if (offScreen) offset = edge;
        else offset = new Vector2(Mathf.Clamp(offset.x, -inset.x, inset.x), Mathf.Clamp(offset.y - 48f, -inset.y, inset.y));
        int meters=Mathf.RoundToInt(Vector3.Distance(localState.Respawning ? objectiveCamera.transform.position : localState.transform.position,world));
        if(!match.Rings.active && meters!=(ball ? ballMeters : shipMeters))
        {
            label.text=(ball ? "Star " : "Dyson ")+meters+" m";
            if(ball) ballMeters=meters; else shipMeters=meters;
        }
        label.rectTransform.anchoredPosition=offset;
        return offset;
    }

    // Cam settles the owner view in LateUpdate. Project against the pose
    // used for this frame's rendering, especially during a fast turn.
    private void LateUpdate()
    {
        if (match && match.Rings.active && localState && ringDial)
        {
            DrawRiftRings();
            return;
        }
        if (!match || !match.StarObjectivesEnabled || !localState || !shipMarker || !ballMarker) return;
        var stars = match.Stars;
        bool carry = match.CarryingStar(localState);
        if (stars.active && objectiveCamera && !stars.energized)
        {
            var ship=PlaceMarker(shipMarker,stars.ship,false);
            if (!carry)
            {
                var ball=PlaceMarker(ballMarker,stars.ball,true);
                if (Mathf.Abs(ball.x-ship.x)<115 && Mathf.Abs(ball.y-ship.y)<55)
                    ballMarker.rectTransform.anchoredPosition=ball+Vector2.up*(ball.y>0 ? -58 : 58);
            }
        }
    }

    private void UpdateRespawnLabel(bool waiting)
    {
        if(respawnLabel) respawnLabel.gameObject.SetActive(waiting);
        if (waiting)
        {
            if (!respawnLabel)
            {
                respawnLabel=CreateText(safeAreaRoot,"",42,TextAnchor.MiddleCenter,Color.white);
                respawnLabel.name="Respawn countdown";
                SetRect(respawnLabel.rectTransform,new Vector2(.5f,.76f),Vector2.zero,new Vector2(540,118));
                respawnLabel.fontStyle=FontStyle.Bold;
                respawnLabel.supportRichText=true;
                respawnLabel.raycastTarget=false;
                respawnLabel.gameObject.AddComponent<Outline>().effectColor=new Color(.04f,.015f,.06f,1);
            }
            int seconds=Mathf.Max(1,Mathf.CeilToInt(localState.RespawnRemaining));
            int countdownKey=seconds*(localState.VoidRespawn ? 1 : -1);
            if(countdownKey!=lastRespawnNumber)
            {
                lastRespawnNumber=countdownKey;
                string cause=localState.VoidRespawn ? "VOID FALL" : "ELIMINATED";
                respawnLabel.text=$"RESPAWNING IN {seconds}\n<size=27><color=#FFBFDF>{cause}</color></size>";
            }
        }
    }

    private void UpdateOverthrowHeader()
    {
        if (!objectiveCamera || !objectiveCamera.isActiveAndEnabled)
        {
            starCamera = localState.GetComponentInChildren<Cam>(true);
            objectiveCamera = starCamera?.GameplayCamera;
        }
        if (!starKit) starKit = localState.GetComponent<PlayerAbilities>();
        if (!actionLabel)
        {
            var button = new GameObject("Grab or throw Star Ball", typeof(RectTransform), typeof(CircleGraphic));
            button.transform.SetParent(safeAreaRoot, false);
            var face = starActionFace = button.GetComponent<CircleGraphic>();
            face.color = new Color(.15f,.11f,.035f,.94f);
            actionLabel = CreateText(face.transform,"Grab",27,TextAnchor.MiddleCenter,Color.white);
            Stretch(actionLabel.rectTransform);
            actionLabel.raycastTarget = false;
            if (!canvas.GetComponent<GraphicRaycaster>()) canvas.gameObject.AddComponent<GraphicRaycaster>();
            starLayout = ControlLayoutSettings.Load().Find("Grab / Throw");
            starViewport = Vector2.zero;
            starTouch = face.gameObject.AddComponent<StarActionTouch>();
            starTouch.press = PressStar;
            starTouch.release = ReleaseStar;
            starTouch.drag = DragStar;
        }
        PositionStarButton();
        var stars = match.Stars;
        bool carry = match.CarryingStar(localState);
        string outcome = shotFeedback.Observe(stars, match.NetworkTime, localState.Respawning);
        if (outcome != null) DisplayHint(outcome, null);
        if (carry != heldPose)
        {
            if (!carry) grabReadyAt = match.NetworkTime + StarMatchState.PickupCooldown;
            else DisplayHint("Star secured  /  Hold Fire to aim", null);
            keyboardFire = false;
            starTouch.Cancel();
            heldPose = carry;
            starKit?.SetStarPose(carry);
        }
        var keyboard = Keyboard.current;
        if (!starKit.VoidShotActive && keyboard != null && keyboard.tKey.wasPressedThisFrame)
            keyboardFire = PressStar();
        if (keyboardFire && keyboard != null && keyboard.tKey.wasReleasedThisFrame)
        {
            keyboardFire = false;
            ReleaseStar();
        }
        string action = carry ? "Fire" : "Grab";
        if(actionLabel.text!=action) actionLabel.text=action;
        if (stars.bubble) grabReadyAt = 0;
        bool canGrab = match.NetworkTime >= grabReadyAt && stars.active && !stars.energized && stars.carrier == 0 &&
            !localState.Respawning && StarMatchState.CanReachBall(localState.transform.position, stars.ball);
        actionLabel.color = canGrab ? Color.yellow : Color.white;
        starActionFace.color = canGrab ? new Color(.56f,.32f,.055f,.97f) : new Color(.15f,.11f,.035f,.94f);
        actionLabel.transform.parent.gameObject.SetActive(stars.active && !stars.energized && !localState.Respawning);
        if (!ballMarker) { ballMarker=Marker(true); shipMarker=Marker(false); phaseText.text="Star Ball"; }
        ballMarker.gameObject.SetActive(stars.active && !carry && !stars.energized);
        shipMarker.gameObject.SetActive(stars.active && !stars.energized);
        int side = match.Side(localState);
        var tutorialStep = match.TutorialStep;
        float ignitionAge = stars.IgnitionAge(match.CinematicTime);
        bool absorbing = stars.energized && ignitionAge < StarMatchState.AbsorptionEnd;
        var promptStep = absorbing && tutorialStep != BoundaryMatchController.StarLesson.None
            ? BoundaryMatchController.StarLesson.None : tutorialStep;
        bool cyan = side == 1;
        int mine = cyan ? stars.cyanScore : stars.orangeScore;
        UpdateTutorialPrompt(promptStep, mine, carry);
        int theirs = cyan ? stars.orangeScore : stars.cyanScore;
        int key = mine * 4 + theirs + (cyan ? 16 : 0);
        if (lastObjectiveScore != key)
        {
            lastObjectiveScore = key;
            phaseFill.fillAmount = mine * .5f;
            timerText.fontSize = 19;
            if (GameManager.I && GameManager.I.TeamMatch)
            {
                phaseText.text = cyan ? "Team Cyan" : "Team Orange";
                phaseFill.color = cyan ? new Color(.12f,.91f,1f) : new Color(1f,.46f,.08f);
                timerText.text = $"Cyan {stars.cyanScore}/2\nOrange {stars.orangeScore}/2";
            }
            else if (GameManager.I && GameManager.I.CpuOpponentName != null)
            {
                phaseText.rectTransform.anchorMax = new Vector2(.48f, 1f);
                timerText.rectTransform.anchorMin = new Vector2(.48f, 0f);
                timerText.resizeTextForBestFit = true;
                timerText.resizeTextMinSize = 13;
                timerText.resizeTextMaxSize = 19;
                timerText.text = $"You {mine}/2\n{GameManager.I.CpuOpponentName} {theirs}/2";
            }
            else timerText.text = !match.OverthrowActive ? $"Goals {mine}" : $"You {mine}/2\nRival {theirs}/2";
        }
        bool clash = Time.unscaledTime < swordClashUntil;
        bool waiting=localState.Respawning && !stars.energized;
        bool showBanner = absorbing || (tutorialStep != BoundaryMatchController.StarLesson.Complete && (stars.energized || clash));
        bannerPanel.gameObject.SetActive(showBanner);
        UpdateRespawnLabel(waiting);
        if (waiting) return;
        if (showBanner)
        {
            bannerTitle.text = !stars.energized ? "SWORD CLASH" : ignitionAge < StarMatchState.CoreAbsorbed
                ? "DYSON IGNITION" : "DYSON IGNITION // CORE ABSORBED";
            bannerHint.text = stars.energized ? "FLAGSHIP TELEMETRY  /  VENTRAL CORE" : "";
            bannerCountdown.text = "";
        }
    }

    private void UpdateTutorialPrompt(BoundaryMatchController.StarLesson step, int goals, bool carry)
    {
        if (step == BoundaryMatchController.StarLesson.None)
        {
            if (tutorialOverlay)
            {
                // During goal absorption only the regular score banner is needed.
                // Keep Exit available for the whole practice session.
                tutorialSpotlight.Hide();
                demonstration.gameObject.SetActive(false);
                tutorialPrompt.transform.parent.gameObject.SetActive(false);
                tutorialOverlay.gameObject.SetActive(match.TutorialStep != BoundaryMatchController.StarLesson.None);
            }
            return;
        }
        if (!tutorialOverlay) BuildTutorialTransmission();
        tutorialOverlay.gameObject.SetActive(true);
        if (!lessonFinished) tutorialPrompt.transform.parent.gameObject.SetActive(true);
        var target = (RectTransform)actionLabel.transform.parent;
        string heading, message;
        bool extended = GameManager.I && GameManager.I.ExtendedStarLesson;
        // Grabbing early locks Dash. Skip optional traversal drills in that
        // case so even an out-of-order learner can finish without dropping.
        if (step != BoundaryMatchController.StarLesson.Complete && tutorialMovement != TutorialMovement.Learned)
        {
            AdvanceTutorialMovement();
            if ((!extended || carry) && (tutorialMovement == TutorialMovement.Jump || tutorialMovement == TutorialMovement.Dash))
                tutorialMovement = TutorialMovement.Learned;
            switch (tutorialMovement)
            {
                case TutorialMovement.Look:
                    Show(extended ? "01 / 08   •   LOOK" : "01 / 05   •   LOOK", DesktopLesson ? "Move the mouse to turn your view." :
                        "Swipe across the right side of the screen to turn your view.");
                    tutorialSpotlight.Focus(tutorialOverlay.rect.center + Vector2.right * tutorialOverlay.rect.width * .22f, new Vector2(310, 180));
                    return;
                case TutorialMovement.Move:
                    Show(extended ? "02 / 08   •   MOVE" : "02 / 05   •   MOVE", DesktopLesson ? "Use WASD or the left joystick to walk a few steps." : "Push the left joystick to walk a few steps.");
                    Highlight(tutorialMoveControl);
                    return;
                case TutorialMovement.Jump:
                    Show("03 / 08   •   JUMP", DesktopLesson ? "Press Space while standing to jump." : "Tap Jump while standing to cross a gap.");
                    Highlight(tutorialJumpControl);
                    return;
                case TutorialMovement.Dash:
                    Show("04 / 08   •   DASH", DesktopLesson ? "Press Q to dash forward." : "Tap Dash for a short burst of speed.");
                    Highlight(TutorialBaseTarget(AbilityId.Dash));
                    return;
            }
        }

        switch (step)
        {
            case BoundaryMatchController.StarLesson.Grapple:
                heading = extended ? "05 / 08   •   GRAPPLE" : "03 / 05   •   GET THE STAR";
                message = DesktopLesson ? "Aim at the star and press F to grapple it, or T to grab it up close." :
                    "Aim at the star and tap Grapple to pull it closer, or tap Grab when in reach.";
                if (extended || !StarMatchState.CanReachBall(localState.transform.position, match.Stars.ball))
                    target = TutorialBaseTarget(AbilityId.Grapple);
                break;
            case BoundaryMatchController.StarLesson.ChargeThrow:
                heading = extended ? "06 / 08   •   GRAB AND THROW" :
                    carry ? "04 / 05   •   THROW INTO THE SPHERE" : "03 / 05   •   GET THE STAR";
                message = carry
                    ? DesktopLesson ? "Hold T and aim at the sphere. Release T to throw." : "Hold Fire and drag to aim at the sphere. Release to throw."
                    : DesktopLesson ? "Move close and press T when Grab lights up." : "Move close to the star. When Grab lights up, tap it.";
                break;
            case BoundaryMatchController.StarLesson.Score:
                heading = extended
                    ? goals == 0 ? "07 / 08   •   SCORE IN THE DYSON SPHERE" : "08 / 08   •   SCORE AGAIN"
                    : goals == 0 ? "04 / 05   •   THROW INTO THE SPHERE" : "05 / 05   •   SCORE AGAIN";
                message = carry
                    ? goals > 0 ? "One more goal wins." : DesktopLesson ? "Aim at the sphere and release T." : "Aim at the sphere and release Fire."
                    : goals == 0 ? "Grab the star and launch it into the Dyson Sphere."
                    : "One goal down! Grab the star and score one more time to finish the tutorial.";
                break;
            default:
                ShowTutorialCongratulations();
                return;
        }
        Show(heading, message);
        if (carry && goals == 0 && shipMarker) tutorialSpotlight.Focus(shipMarker.rectTransform);
        else if (carry && goals > 0) tutorialSpotlight.Hide();
        else tutorialSpotlight.Focus(target);

        void Show(string title, string body)
        {
            if (tutorialTelemetry.text != title || tutorialPrompt.text != body)
            {
                tutorialStepAt = Time.unscaledTime;
                tutorialTelemetry.text = title;
                tutorialPrompt.text = body;
            }
            bool stalled = Time.unscaledTime - tutorialStepAt > 6f;
            demonstration.gameObject.SetActive(stalled);
            if (stalled)
            {
                demonstration.text = tutorialMovement switch
                {
                    TutorialMovement.Look => "LOOK    <    +    >",
                    TutorialMovement.Move => "MOVE    /    WALK FORWARD",
                    TutorialMovement.Jump => "JUMP    /    LAND FIRST",
                    TutorialMovement.Dash => "DASH    /    FACE OPEN GROUND",
                    _ => carry ? "AIM AT THE BLUE RING" : "FOLLOW THE GOLD STAR"
                };
                float offset = EZTheme.MotionEnabled ? Mathf.Sin(Time.unscaledTime * 3f) * 18f : 0f;
                demonstration.rectTransform.anchoredPosition = new Vector2(offset, -127);
            }
        }
        void Highlight(RectTransform control)
        {
            if (control) tutorialSpotlight.Focus(control);
            else tutorialSpotlight.Focus(tutorialOverlay.rect.center, new Vector2(310, 180));
        }
    }

    private void ShowTutorialCongratulations()
    {
        if (lessonFinished) return;
        lessonFinished = true;
        tutorialSpotlight.Hide();
        demonstration.gameObject.SetActive(false);
        tutorialPrompt.transform.parent.gameObject.SetActive(false);
        var safe = tutorialExitControl.parent;
        var shade = CreateImage(tutorialOverlay, "Tutorial complete", new Color(.012f, .015f, .055f, .90f));
        EZ.Stretch(shade.rectTransform);
        shade.rectTransform.SetSiblingIndex(safe.GetSiblingIndex());
        shade.raycastTarget = true;
        var title = CreateText(safe, "CONGRATULATIONS!", 54, TextAnchor.MiddleCenter, TutorialSpotlight.Signal);
        SetRect(title.rectTransform, Vector2.one * .5f, new Vector2(0, 94), new Vector2(820, 82));
        var detail = CreateText(safe, match.Rings.active ?
            $"You broke the tie and held the lead for {RiftRound.HoldSeconds} seconds." :
            firstIgnitionAlreadyOwned ? "You scored twice in the Dyson Sphere!" :
            "You scored twice in the Dyson Sphere!\nFirst Ignition unlocked.", 28,
            TextAnchor.MiddleCenter, Color.white);
        SetRect(detail.rectTransform, Vector2.one * .5f, Vector2.zero, new Vector2(800, 92));
        tutorialExitControl.sizeDelta = new Vector2(188, 72);
        tutorialExitControl.Find("Label").GetComponent<TMPro.TMP_Text>().text = "HOME";
        StarTutorialWalkthrough.Pin(tutorialExitControl.GetComponent<Button>(), Vector2.one * .5f, new Vector2(245, -112));
        var replay = EZRestyle.MakeButton(safe, "Replay lesson", "REPLAY LESSON", new Vector2(260, 72),
            EZRestyle.Variant.Secondary, () => GameManager.I?.ReplayTutorial(false));
        var duel = EZRestyle.MakeButton(safe, "Practice duel", "PLAY VS CPU", new Vector2(230, 72),
            EZRestyle.Variant.Primary, () => GameManager.I?.ReplayTutorial(true));
        StarTutorialWalkthrough.FitButtonLabel(replay);
        StarTutorialWalkthrough.FitButtonLabel(duel);
        StarTutorialWalkthrough.Pin(replay, Vector2.one * .5f, new Vector2(0, -112));
        StarTutorialWalkthrough.Pin(duel, Vector2.one * .5f, new Vector2(-265, -112));
    }

    private RectTransform TutorialBaseTarget(AbilityId id)
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
        return starKit ? starKit.TutorialBaseControl(id) : null;
#else
        return null;
#endif
    }

    private void AdvanceTutorialMovement()
    {
        if (!tutorialFighter || !tutorialFighter.rb || !objectiveCamera || localState.Respawning) return;
        switch (tutorialMovement)
        {
            case TutorialMovement.Look:
                if (!tutorialHasLookStart)
                {
                    tutorialLookStart = objectiveCamera.transform.rotation;
                    tutorialHasLookStart = true;
                }
                else if (Quaternion.Angle(tutorialLookStart, objectiveCamera.transform.rotation) >= 12f)
                {
                    tutorialMoveStart = tutorialFighter.rb.position;
                    tutorialMovement = TutorialMovement.Move;
                }
                break;
            case TutorialMovement.Move:
                if (tutorialFighter.moveInput.sqrMagnitude > .09f &&
                    Vector3.ProjectOnPlane(tutorialFighter.rb.position - tutorialMoveStart, Vector3.up).sqrMagnitude >= 4f)
                {
                    tutorialJumpCount = tutorialFighter.GroundJumpCount;
                    tutorialMovement = TutorialMovement.Jump;
                }
                break;
            case TutorialMovement.Jump:
                if (tutorialFighter.GroundJumpCount != tutorialJumpCount)
                    tutorialMovement = TutorialMovement.Dash;
                break;
            case TutorialMovement.Dash:
                if (tutorialDash && tutorialDash.IsActive) tutorialMovement = TutorialMovement.Learned;
                break;
        }
    }

    private void BuildTutorialTransmission()
    {
        firstIgnitionAlreadyOwned = GameManager.I && GameManager.I.HasStarTutorialFeat;
        tutorialFighter = localState.GetComponent<PlayerMovement>();
        tutorialDash = localState.GetComponentInChildren<DashAbility>(true);
        foreach (var stick in FindObjectsByType<UnityEngine.InputSystem.OnScreen.OnScreenStick>(FindObjectsSortMode.None))
            if (stick.gameObject.scene == localState.gameObject.scene && stick.controlPath == "<Gamepad>/leftStick")
                tutorialMoveControl = (RectTransform)stick.transform;
        foreach (var button in FindObjectsByType<UnityEngine.InputSystem.OnScreen.OnScreenButton>(FindObjectsSortMode.None))
            if (button.gameObject.scene == localState.gameObject.scene && button.controlPath == "<Gamepad>/rightTrigger")
                tutorialJumpControl = (RectTransform)button.transform;

        var overlay = new GameObject("Guided movement and Star Ball", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
        tutorialOverlay = (RectTransform)overlay.transform;
        tutorialOverlay.SetParent(canvas.transform, false);
        EZ.Stretch(tutorialOverlay);
        var guideCanvas = overlay.GetComponent<Canvas>();
        guideCanvas.overrideSorting = true;
        guideCanvas.sortingOrder = 190;
        tutorialSpotlight = new TutorialSpotlight(tutorialOverlay, false);

        var content = new GameObject("Tutorial safe area", typeof(RectTransform), typeof(SafeAreaFitter));
        var safe = (RectTransform)content.transform;
        safe.SetParent(tutorialOverlay, false);
        EZ.Stretch(safe);
        demonstration = CreateText(safe, "", 22, TextAnchor.MiddleCenter, TutorialSpotlight.Signal);
        demonstration.name = "Next action";
        SetRect(demonstration.rectTransform, Vector2.one * .5f, new Vector2(0, -127), new Vector2(500, 45));
        demonstration.gameObject.AddComponent<Outline>().effectColor = Color.black;
        demonstration.gameObject.SetActive(false);
        var backing = CreateImage(safe, "Star Ball tutorial", new Color(.027f, .025f, .09f, .98f));
        backing.raycastTarget = false;
        var rect = backing.rectTransform;
        rect.anchorMin = new Vector2(.19f, 1f);
        rect.anchorMax = new Vector2(.81f, 1f);
        rect.anchoredPosition = new Vector2(0, match.Rings.active ? -217 : -178);
        rect.sizeDelta = new Vector2(0, 112);
        tutorialTelemetry = CreateText(rect, "", 20, TextAnchor.MiddleCenter, TutorialSpotlight.Signal);
        EZ.Stretch(tutorialTelemetry.rectTransform, 10, 78, 10, 5);
        tutorialPrompt = CreateText(rect, "", 24, TextAnchor.MiddleCenter, Color.white);
        EZ.Stretch(tutorialPrompt.rectTransform, 16, 6, 16, 32);
        tutorialPrompt.raycastTarget = tutorialTelemetry.raycastTarget = false;
        tutorialPrompt.resizeTextForBestFit = tutorialTelemetry.resizeTextForBestFit = true;
        tutorialPrompt.resizeTextMinSize = tutorialTelemetry.resizeTextMinSize = 14;
        tutorialPrompt.resizeTextMaxSize = 24;
        tutorialTelemetry.resizeTextMaxSize = 20;

        var exit = EZRestyle.MakeButton(safe, "Escape Tutorial", "EXIT TUTORIAL", new Vector2(185, 52),
            EZRestyle.Variant.Secondary, () => GameManager.I?.ExitGameToPlayPanel());
        StarTutorialWalkthrough.FitButtonLabel(exit);
        tutorialExitControl = (RectTransform)exit.transform;
        StarTutorialWalkthrough.Pin(exit, Vector2.one, new Vector2(-12, -12));
    }

    private void PositionStarButton()
    {
        var safe = (RectTransform)safeAreaRoot;
        var button = (RectTransform)actionLabel.transform.parent;
        if (starLayout != null)
        {
            Vector2 viewport = ((RectTransform)canvas.transform).rect.size;
            if (viewport != starViewport)
            {
                starViewport = viewport;
                button.SetParent(canvas.transform, false);
                button.sizeDelta = Vector2.one * ControlLayoutSettings.ControlDiameter("Grab / Throw", viewport.y, 170) * starLayout.scale;
                ControlLayoutSettings.PlaceInViewport(button, starLayout, viewport);
            }
            return;
        }
        float unit = safe.rect.height * .1f;
        Vector2 topInSafe = new Vector2(safe.rect.xMax - 1.43f * unit, safe.rect.yMin + 4.8f * unit);
        var firstAbility = starKit ? starKit.FirstAbilityControl : null;
        if (firstAbility != starReferenceControl)
        {
            starReferenceControl = firstAbility;
            starReferenceSector = firstAbility ? firstAbility.GetComponentInChildren<ColiseumTouchArc>() : null;
            starReferenceCanvas = firstAbility ? firstAbility.GetComponentInParent<Canvas>() : null;
        }
        if (firstAbility)
        {
            var eventCamera = starReferenceCanvas && starReferenceCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? starReferenceCanvas.worldCamera : null;
            var sector = starReferenceSector;
            Vector3 top = sector
                ? sector.rectTransform.TransformPoint(Vector3.up * sector.outer)
                : firstAbility.TransformPoint(new Vector3(firstAbility.rect.center.x, firstAbility.rect.yMax));
            Vector2 screenTop = RectTransformUtility.WorldToScreenPoint(eventCamera, top);
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(safe, screenTop, null, out var abilityTop))
                topInSafe = abilityTop;
        }

        Rect bounds = ControlLayoutSettings.StarButtonRect(safe.rect, topInSafe, canvas.scaleFactor);
        Vector2 offset = bounds.center - safe.rect.center;
        Vector2 size = bounds.size;
        if (button.anchoredPosition != offset || button.sizeDelta != size)
        {
            SetRect(button, Vector2.one * .5f, offset, size);
        }
    }

    private Cam starCamera;
    private StarActionTouch starTouch;
    private bool keyboardFire;

    internal static void CancelStarInput()
    {
        var hud = activeInstance;
        if (!hud) return;
        hud.keyboardFire = false;
        if (hud.starTouch) hud.starTouch.Cancel();
    }

    private bool PressStar()
    {
        if (!starCamera || !starKit || starKit.VoidShotActive || !localState || localState.Respawning) return false;
        if (match.CarryingStar(localState)) return true;
        var stars = match.Stars;
        if (!stars.active || stars.energized) return false;
        string hint = stars.carrier != 0 ? "Star already held" :
            match.NetworkTime < grabReadyAt ? "Grab cooling down" :
            StarMatchState.PickupHint(localState.transform.position, stars.ball);
        if (hint != null) DisplayHint(hint, starActionFace.rectTransform);
        // Keep the authoritative attempt even if the last local snapshot was out of range.
        starKit.StarButton(false, starCamera.CrosshairRay().direction, false);
        return false;
    }

    private void DragStar(Vector2 delta)
    {
        if (starCamera && starCamera.swipe) starCamera.swipe.SubmitLookDelta(delta);
    }

    private void ReleaseStar()
    {
        if (starCamera && starKit && !starKit.VoidShotActive && localState && !localState.Respawning &&
            match && match.CarryingStar(localState))
            starKit.StarButton(true, starCamera.CrosshairRay().direction, false);
    }
}

public sealed class StarActionTouch : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler
{
    internal System.Func<bool> press;
    internal System.Action release;
    internal System.Action<Vector2> drag;
    private int? finger;

    public void OnPointerDown(PointerEventData e)
    {
        if (!finger.HasValue && press()) finger = e.pointerId;
    }

    public void OnDrag(PointerEventData e)
    {
        if (finger == e.pointerId) drag(e.delta);
    }

    public void OnPointerUp(PointerEventData e)
    {
        if (finger != e.pointerId) return;
        Cancel();
        release();
    }

    internal void Cancel() => finger = null;
    private void OnDisable() => Cancel();
}

public sealed class StarObjectiveGlyph : MaskableGraphic
{
    internal bool star;
    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        int n=star ? 10 : 20;
        for(int i=0;i<n;i++)
        {
            float angle=i*Mathf.PI*2/n;
            var direction=new Vector2(Mathf.Sin(angle),Mathf.Cos(angle));
            vh.AddVert(direction*(star && i%2==1 ? 4f : 10f),color,Vector2.zero);
            vh.AddVert(direction*(star ? 0f : 6f),color,Vector2.zero);
        }
        for(int i=0;i<n;i++)
        {
            int next=(i+1)%n*2;
            vh.AddTriangle(i*2,next,i*2+1);
            if(!star) vh.AddTriangle(next,next+1,i*2+1);
        }
    }
}
