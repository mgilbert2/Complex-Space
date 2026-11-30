using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

public class ExperimenterSceneMenu : MonoBehaviour
{
    public static ExperimenterSceneMenu Instance { get; private set; }

    [Header("Experimenter Scene List")]
    [Tooltip("Exact names of the scenes (must also be added to File -> Build Settings).")]
    public List<string> sceneNames = new List<string>();

    bool menuOpen;
    CursorLockMode previousLockState;
    bool previousCursorVisible;
    Vector2 scrollPos;
    GUIStyle boxStyle, headerStyle, buttonStyle;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    void Update()
    {
        if (Keyboard.current == null) return;

        // Keybind: Left Ctrl + Left Shift + M (Menu)
        bool ctrlHeld = Keyboard.current.leftCtrlKey.isPressed || Keyboard.current.rightCtrlKey.isPressed;
        bool shiftHeld = Keyboard.current.leftShiftKey.isPressed || Keyboard.current.rightShiftKey.isPressed;
        bool mPressed = Keyboard.current.mKey.wasPressedThisFrame;

        if (ctrlHeld && shiftHeld && mPressed)
        {
            ToggleMenu(!menuOpen);
        }
    }

    public void ToggleMenu(bool open)
    {
        if (menuOpen == open) return;
        menuOpen = open;

        if (menuOpen)
        {
            // Save current cursor state and unlock it so experimenter can click buttons
            previousLockState = Cursor.lockState;
            previousCursorVisible = Cursor.visible;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            InputManager.pauseInput = true;
        }
        else
        {
            // Restore participant cursor state and unpause
            Cursor.lockState = previousLockState;
            Cursor.visible = previousCursorVisible;
            InputManager.pauseInput = false;
        }
    }

    void LoadSelectedScene(string sceneName)
    {
        menuOpen = false;
        InputManager.pauseInput = false;
        Time.timeScale = 1f;
        SceneManager.LoadScene(sceneName);
    }

    void OnGUI()
    {
        if (!menuOpen) return;

        if (boxStyle == null)
        {
            boxStyle = new GUIStyle(GUI.skin.box) { padding = new RectOffset(16, 16, 16, 16) };
            headerStyle = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = 16, fixedHeight = 38 };
        }

        // Dim background
        GUI.color = new Color(0, 0, 0, 0.75f);
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = Color.white;

        float width = 380f;
        float height = Mathf.Min(Screen.height - 80f, 140f + sceneNames.Count * 46f);
        Rect panelRect = new Rect((Screen.width - width) * 0.5f, (Screen.height - height) * 0.5f, width, height);

        GUILayout.BeginArea(panelRect, boxStyle);
        GUILayout.Label("Experimenter Scene Select", headerStyle);
        GUILayout.Space(10);

        scrollPos = GUILayout.BeginScrollView(scrollPos);
        string activeScene = SceneManager.GetActiveScene().name;

        for (int i = 0; i < sceneNames.Count; i++)
        {
            string sName = sceneNames[i];
            string label = (sName == activeScene) ? $"{sName} (Current)" : sName;
            if (GUILayout.Button(label, buttonStyle))
            {
                LoadSelectedScene(sName);
            }
            GUILayout.Space(4);
        }
        GUILayout.EndScrollView();

        GUILayout.Space(8);
        if (GUILayout.Button("Close Menu (Ctrl+Shift+M)", buttonStyle))
        {
            ToggleMenu(false);
        }
        GUILayout.EndArea();
    }
}