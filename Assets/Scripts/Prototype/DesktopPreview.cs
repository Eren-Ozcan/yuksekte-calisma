using System.Collections;
using UnityEngine;

/// <summary>
/// Desktop preview without a headset (Windows build made by DesktopBuild in the editor).
/// The build scene has no OVRManager, OVRCameraRig or hands, so nothing drives the head; this component does.
/// Two views, switched with F:
/// - Trainee's eyes: the head sits at a fixed eye height and the mouse turns it.
/// - Free camera: fly anywhere (mouse, WASD, E up, Q down, Shift faster) while the film runs on its own and a
///   grey-box worker (<see cref="PreviewCharacter"/>) is carried onto the plank, walks, and falls at `kick`.
/// The fixed film starts after 3 s without mouse movement; when the voice waits (VoiceWaits) only Space starts it
/// (slice 2, A1). Space also starts the fixed film at once. R = back to Idle. N = the trainer's escape while the voice
/// waits for an action (slice 2, A2: the action completes as assisted). In the trainee's eyes during a walk-mode run,
/// W A S D or the arrow keys walk and Q / E turn, as the thumbsticks do on the headset (slice 2, B1; held, Q / E turn
/// smoothly like the right stick, slice 3, W1.3). G held = a hand takes the harness (slice 3, W3): a preview hand sits
/// along the view, as far as the harness ahead up to previewHandReach, and takes it when that is within reach, as an
/// index trigger does; letting go of G lets go of it.
/// 1 / 2 / 3 / 4 = fall variant A / B / C / Void for the next run. Esc = free the mouse, click = capture it again.
/// Only for judging layout and timing on a monitor: no stereo, no real head motion.
/// Started with -selfTest, it takes screenshots at fixed moments into the given folder and quits (build check).
/// </summary>
public class DesktopPreview : MonoBehaviour
{
    [SerializeField] Transform head;
    [SerializeField] Camera eyeCamera;
    [SerializeField] FilmDirector director;
    [SerializeField] PreviewCharacter character;
    [SerializeField] float eyeHeight = 1.65f;
    [SerializeField] float verticalFov = 75f;
    [SerializeField] float mouseSensitivity = 2f;
    [SerializeField] float flySpeed = 6f;
    [Tooltip("Preview only: the farthest the stand-in hand for the harness (G) sits along the view, metres (an arm's length).")]
    [SerializeField] float previewHandReach = 0.8f;

    float yaw;
    float pitch;
    float flyYaw;
    float flyPitch;
    bool flying;
    Camera flyCamera;
    Renderer[] feet;
    GUIStyle helpStyle;

    void Awake()
    {
        head.localPosition = new Vector3(0f, eyeHeight, 0f);
        head.localRotation = Quaternion.identity;
        eyeCamera.fieldOfView = verticalFov;

        var flyObject = new GameObject("FreeCamera");
        flyCamera = flyObject.AddComponent<Camera>();
        flyCamera.CopyFrom(eyeCamera);
        flyCamera.fieldOfView = verticalFov;
        flyCamera.enabled = false;
        // The fade quad and its text hang on the eye: keep them out of the free camera's view.
        const int eyeOnlyLayer = 31;
        foreach (var t in eyeCamera.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = eyeOnlyLayer;
        flyCamera.cullingMask = eyeCamera.cullingMask & ~(1 << eyeOnlyLayer);
        // Start in the side street beside the gap, a few metres below the slab: the plank above, the street below.
        SetFlyPose(new Vector3(13f, -3f, 3f), new Vector3(-1f, 0.05f, 0f));

        var feetObject = FindFirstObjectByType<FeetStandIn>();
        feet = feetObject != null ? feetObject.GetComponentsInChildren<Renderer>() : new Renderer[0];
        SetFlying(false);

        // Walk mode (slice 2, B1): the keys stand in for the thumbsticks in the trainee's eyes. W A S D or the arrows
        // walk, Q / E held turn smoothly like the right stick (slice 3, W1.3; with smoothTurn off a press is a flick).
        // Nothing while flying or in the self test.
        var walk = FindFirstObjectByType<WalkControls>();
        if (walk != null)
        {
            walk.MoveOverride = KeyWalk;
            walk.TurnOverride = KeyTurn;
        }
        // The harness (slice 3, W3): G held is the right hand's index trigger, the hand a stand-in along the view.
        harness = FindFirstObjectByType<HarnessGrab>();
        if (harness != null)
        {
            harness.HandOverride = PreviewHand;
            harness.InputOverride = right => new HarnessGrab.GrabInput(false, right && KeysWalk && Input.GetKey(KeyCode.G));
        }

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    bool KeysWalk => !flying && SelfTestFolder() == null;

    HarnessGrab harness;

    /// <summary>
    /// The stand-in right hand for the harness: palm down along the view, as far ahead as the harness is (from 0.3 m up
    /// to previewHandReach), so looking at the harness within an arm's length brings the hand to it.
    /// </summary>
    (bool, HandFrame) PreviewHand(bool right)
    {
        if (!right || !KeysWalk || harness == null) return (false, default);
        Vector3 f = head.forward, r = head.right;
        float along = Mathf.Clamp(Vector3.Dot(harness.Centre - head.position, f), 0.3f, previewHandReach);
        Vector3 wrist = head.position + f * (along - 0.05f);
        // Right hand, palm down, fingers ahead: the index on the left.
        return (true, HandFrame.From(wrist, wrist + f * 0.09f - r * 0.035f, wrist + f * 0.08f + r * 0.035f, true));
    }

    Vector2 KeyWalk()
    {
        if (!KeysWalk) return Vector2.zero;
        float x = 0f, y = 0f;
        if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) y += 1f;
        if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) y -= 1f;
        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) x += 1f;
        if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) x -= 1f;
        return Vector2.ClampMagnitude(new Vector2(x, y), 1f);
    }

    Vector2 KeyTurn()
    {
        if (!KeysWalk) return Vector2.zero;
        float x = 0f;
        if (Input.GetKey(KeyCode.E)) x += 1f;
        if (Input.GetKey(KeyCode.Q)) x -= 1f;
        return new Vector2(x, 0f);
    }

    void SetFlyPose(Vector3 position, Vector3 lookDirection)
    {
        flyCamera.transform.position = position;
        var euler = Quaternion.LookRotation(lookDirection).eulerAngles;
        flyYaw = euler.y;
        flyPitch = euler.x > 180f ? euler.x - 360f : euler.x;
        flyCamera.transform.rotation = Quaternion.Euler(flyPitch, flyYaw, 0f);
    }

    void SetFlying(bool value)
    {
        flying = value;
        flyCamera.enabled = value;
        eyeCamera.enabled = !value;
        if (character != null) character.SetVisible(value);
        foreach (var r in feet) r.enabled = !value;
    }

    void Update()
    {
        // In the self test the window may get keys meant for another window: ignore all input.
        if (SelfTestFolder() != null) return;
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        else if (Input.GetMouseButtonDown(0))
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
        if (Input.GetKeyDown(KeyCode.F)) SetFlying(!flying);

        bool look = Cursor.lockState == CursorLockMode.Locked;
        float dx = look ? Input.GetAxis("Mouse X") * mouseSensitivity : 0f;
        float dy = look ? Input.GetAxis("Mouse Y") * mouseSensitivity : 0f;

        if (flying)
        {
            flyYaw += dx;
            flyPitch = Mathf.Clamp(flyPitch - dy, -89f, 89f);
            var t = flyCamera.transform;
            t.rotation = Quaternion.Euler(flyPitch, flyYaw, 0f);
            Vector3 move = Vector3.zero;
            if (Input.GetKey(KeyCode.W)) move += t.forward;
            if (Input.GetKey(KeyCode.S)) move -= t.forward;
            if (Input.GetKey(KeyCode.D)) move += t.right;
            if (Input.GetKey(KeyCode.A)) move -= t.right;
            if (Input.GetKey(KeyCode.E)) move += Vector3.up;
            if (Input.GetKey(KeyCode.Q)) move -= Vector3.up;
            float speed = flySpeed * (Input.GetKey(KeyCode.LeftShift) ? 4f : 1f);
            t.position += move.normalized * speed * Time.deltaTime;
        }
        else if (look)
        {
            yaw += dx;
            pitch = Mathf.Clamp(pitch - dy, -85f, 85f);
            head.localRotation = Quaternion.Euler(pitch, yaw, 0f);
        }

        if (director != null)
        {
            if (Input.GetKeyDown(KeyCode.Space) && director.Current == FilmDirector.Phase.Idle) director.StartRun();
            if (Input.GetKeyDown(KeyCode.R)) director.GoIdle();
            if (Input.GetKeyDown(KeyCode.N)) director.TrainerEscape();
            if (Input.GetKeyDown(KeyCode.Alpha1)) director.Settings.fallVariant = FallVariant.A;
            if (Input.GetKeyDown(KeyCode.Alpha2)) director.Settings.fallVariant = FallVariant.B;
            if (Input.GetKeyDown(KeyCode.Alpha3)) director.Settings.fallVariant = FallVariant.C;
            if (Input.GetKeyDown(KeyCode.Alpha4)) director.Settings.fallVariant = FallVariant.Void;
            // Vertigo variants (package 8): V cycles Stretch, Drop, DollyZoom, None.
            if (Input.GetKeyDown(KeyCode.V)) director.Settings.vertigoVariant = PrototypeSettings.NextVertigo(director.Settings.vertigoVariant);
        }
    }

    void OnGUI()
    {
        helpStyle ??= new GUIStyle(GUI.skin.label) { fontSize = 18, normal = { textColor = Color.white } };
        // User-facing text stays Turkish (product language).
        string help = flying
            ? "SERBEST KAMERA   Fare: bak   W A S D: git   E / Q: yukarı / aşağı   Shift: hızlı   F: karakter gözü   R: baştan   Esc: imleci bırak"
            : "KARAKTER GÖZÜ   Fare: etrafa bak   W A S D / oklar: yürü   Q / E: dön   G (basılı): kemeri tut   Boşluk: başlat   N: bekleyen adımı geç   F: serbest kamera   R: baştan   Esc: imleci bırak   Alt+F4: çık";
        GUI.Label(new Rect(16, 12, 1800, 30), help, helpStyle);
        if (director != null && SelfTestFolder() == null)
        {
            string state = director.Current == FilmDirector.Phase.Idle
                ? (director.StartsByItself ? "Bekleme: fareyi 3 sn oynatmayınca başlar" : "Bekleme: Boşluk ile başlar")
                : director.Timeline.Holding
                    ? $"Süre {director.Timeline.Time:0.0} sn   Ses bekliyor {director.Timeline.HeldFor:0} sn (N: geç)"
                    : $"Süre {director.Timeline.Time:0.0} sn";
            GUI.Label(new Rect(16, 40, 1800, 30), $"{state}   Düşme: {director.Settings.fallVariant} (1 / 2 / 3 / 4)   Baş dönmesi: {director.Settings.vertigoVariant} (V)", helpStyle);
        }
    }

    IEnumerator Start()
    {
        string folder = SelfTestFolder();
        if (folder == null) yield break;
        // The self test runs while another window may have the focus; an unfocused player pauses otherwise.
        Application.runInBackground = true;
        System.IO.Directory.CreateDirectory(folder);
        // Nobody acts in the self test and its captures are timed on the fixed film: the voice does not wait here.
        director.Settings.interaction = InteractionModel.FixedFilm;
        var timeline = director.Timeline;
        var rig = head.root;

        yield return new WaitForSeconds(1.5f);
        yield return CaptureAndWait(folder, "desktop_01_idle.png");
        // Idle starts the film by itself after 3 s of stillness.
        while (director.Current == FilmDirector.Phase.Idle) yield return null;
        Quaternion runRotation = rig.rotation;
        Debug.Log($"[DesktopPreview] Run started; head height {director.StartHeadHeight:0.00}, rig yaw {runRotation.eulerAngles.y:0.0}");

        yield return Until(timeline, 20f);
        yield return CaptureAndWait(folder, "desktop_02_slab.png");
        yield return Until(timeline, timeline.TimeOf("harness") + 0.05f);
        yield return CaptureAndWait(folder, "desktop_03_lightning.png");
        yield return Until(timeline, timeline.TimeOf("step_on") + 5f);
        yield return CaptureAndWait(folder, "desktop_04_first_glide_done.png");
        head.localRotation = Quaternion.Euler(65f, 10f, 0f);
        yield return Until(timeline, timeline.TimeOf("step_on") + 8.5f);
        Debug.Log($"[DesktopPreview] Looking down 65 degrees for 3.5 s on the plank: vertigo scale {Shader.GetGlobalFloat(VertigoEffect.ScaleId):0.00}");
        yield return CaptureAndWait(folder, "desktop_05_look_down_vertigo.png");
        head.localRotation = Quaternion.identity;
        yield return Until(timeline, timeline.TimeOf("one_more") + 5f);
        yield return CaptureAndWait(folder, "desktop_06_second_glide_done.png");
        head.localRotation = Quaternion.Euler(50f, 0f, 0f);
        yield return Until(timeline, timeline.TimeOf("jolt") - 0.5f);
        yield return CaptureAndWait(folder, "desktop_07_sway.png");
        head.localRotation = Quaternion.identity;

        SetFlying(true);
        SetFlyPose(new Vector3(11f, -2f, 2.2f), new Vector3(-1f, 0.12f, 0.1f));
        yield return Until(timeline, timeline.TimeOf("kick") + 0.5f);
        Debug.Log($"[DesktopPreview] Kick +0.5 s: rig rotation unchanged {Quaternion.Angle(rig.rotation, runRotation) < 0.01f}, head y {head.position.y:0.00}");
        yield return CaptureAndWait(folder, "desktop_08_free_camera_falling.png");
        yield return Until(timeline, timeline.TimeOf("cut") + 1.5f);
        yield return CaptureAndWait(folder, "desktop_09_free_camera_landed.png");
        Debug.Log($"[DesktopPreview] Cut: drop {director.DropAtCut:0.00} m, eye above street {director.EyeAboveStreetAtCut:0.00} m, variant {director.Settings.fallVariant}");
        SetFlying(false);

        yield return Until(timeline, timeline.TimeOf("wake") + 2.5f);
        yield return CaptureAndWait(folder, "desktop_10_bedroom.png");
        head.localRotation = Quaternion.Euler(40f, 0f, 0f);
        yield return Until(timeline, timeline.TimeOf("check_body"));
        yield return CaptureAndWait(folder, "desktop_11_bedroom_look_down.png");
        head.localRotation = Quaternion.identity;
        float end = timeline.TimeOf("end");
        var s = director.Settings;
        yield return Until(timeline, end + s.endHold + s.endFade + 1f);
        yield return CaptureAndWait(folder, "desktop_12_end_text.png");
        float waited = 0f;
        while (director.Current != FilmDirector.Phase.Idle && waited < 20f) { waited += Time.deltaTime; yield return null; }
        yield return new WaitForSeconds(1f);
        yield return CaptureAndWait(folder, "desktop_13_idle_again.png");
        yield return new WaitForSeconds(1f);
        Debug.Log($"[DesktopPreview] Self test done. Back to Idle: {director.Current == FilmDirector.Phase.Idle}");
        Application.Quit();
    }

    // ScreenCapture grabs the end of the frame: wait for it before the next change of view or head pose.
    IEnumerator CaptureAndWait(string folder, string name)
    {
        Capture(folder, name);
        yield return null;
        yield return null;
    }

    static IEnumerator Until(CueTimeline timeline, float time)
    {
        while (timeline.Running && timeline.Time < time) yield return null;
    }

    void Capture(string folder, string name)
    {
        ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(folder, name));
        Debug.Log($"[DesktopPreview] {name}: t {director.Timeline.Time:0.0}, phase {director.Current}, flying {flying}, head at {head.position}");
    }

    static string SelfTestFolder()
    {
        var args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "-selfTest") return args[i + 1];
        }
        return null;
    }
}
