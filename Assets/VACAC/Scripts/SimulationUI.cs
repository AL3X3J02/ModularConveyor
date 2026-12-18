using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// The on-screen controls: a toolbar with one button per conveyor, pause and speed, and live stats.
public class SimulationUI : MonoBehaviour
{
    public BuildController build;

    [Tooltip("Optional: adds Save, Load and Clear buttons and shows their messages.")]
    public LayoutSaver saver;

    [Header("Toolbar")]
    [Tooltip("The panel with the Horizontal Layout Group. Buttons are created inside it.")]
    public Transform toolbar;
    [Tooltip("A button prefab with a TextMeshPro label.")]
    public Button toolButtonPrefab;
    public Color normalColor = new Color(0.22f, 0.24f, 0.29f);
    public Color activeColor = new Color(1f, 0.62f, 0.15f);
    public Vector2 buttonSize = new Vector2(170f, 70f);

    [Header("Simulation")]
    public Button pauseButton;
    public TMP_Text pauseLabel;
    public Slider speedSlider;
    public TMP_Text speedLabel;

    [Header("Stats")]
    public TMP_Text statsText;

    readonly List<Image> conveyorButtons = new List<Image>();
    Image deleteButton;

    bool paused;
    float speed = 1f;
    float statsTimer;

    void Start()
    {
        // One button per conveyor prefab, so adding a prefab to the build list adds a button too.
        for (int i = 0; i < build.conveyorPrefabs.Length; i++)
        {
            int index = i; // a copy for the button to remember (see the notes)
            string label = $"{build.conveyorPrefabs[i].name}\n<size=70%>{i + 1}</size>";
            conveyorButtons.Add(AddToolButton(label, () => build.Select(index)));
        }
        AddToolButton("Rotate\n<size=70%>R</size>", build.Rotate);
        deleteButton = AddToolButton("Delete\n<size=70%>X</size>", build.StartDeleting);

        if (saver != null)
        {
            AddToolButton("Save\n<size=70%>F5</size>", saver.Save);
            AddToolButton("Load\n<size=70%>F9</size>", saver.Load);
            AddToolButton("Clear", saver.Clear);
        }

        pauseButton.onClick.AddListener(TogglePause);

        speedSlider.minValue = 0.25f;
        speedSlider.maxValue = 3f;
        speedSlider.value = 1f;
        speedSlider.onValueChanged.AddListener(SetSpeed);

        ApplyTime();
        UpdateStats();
    }

    void OnDestroy() => Time.timeScale = 1f; // never leave the game paused or fast-forwarded

    Image AddToolButton(string label, UnityAction onClick)
    {
        Button button = Instantiate(toolButtonPrefab, toolbar);
        button.GetComponentInChildren<TMP_Text>().text = label;
        button.onClick.AddListener(onClick);

        // Tell the toolbar's layout how big each button wants to be.
        LayoutElement size = button.GetComponent<LayoutElement>();
        if (size == null) size = button.gameObject.AddComponent<LayoutElement>();
        size.preferredWidth = buttonSize.x;
        size.preferredHeight = buttonSize.y;

        return button.GetComponent<Image>();
    }

    void Update()
    {
        // Keep keyboard focus off the UI. Otherwise, after clicking a button, Space would "press" it
        // again, and a clicked slider would steal the arrow keys from the camera.
        EventSystem events = EventSystem.current;
        Mouse mouse = Mouse.current;
        if (events != null && events.currentSelectedGameObject != null && mouse != null && !mouse.leftButton.isPressed)
            events.SetSelectedGameObject(null);

        Keyboard kb = Keyboard.current;
        if (kb != null && kb.spaceKey.wasPressedThisFrame) TogglePause();

        // Light up the button for whatever the build controller is doing.
        for (int i = 0; i < conveyorButtons.Count; i++)
            conveyorButtons[i].color = build.SelectedIndex == i ? activeColor : normalColor;
        deleteButton.color = build.IsDeleting ? activeColor : normalColor;

        // Stats four times a second is plenty. Unscaled time, so it still updates while paused.
        statsTimer -= Time.unscaledDeltaTime;
        if (statsTimer <= 0f)
        {
            statsTimer = 0.25f;
            UpdateStats();
        }
    }

    void TogglePause()
    {
        paused = !paused;
        ApplyTime();
    }

    void SetSpeed(float value)
    {
        speed = value;
        ApplyTime();
    }

    /// Time.timeScale slows down or speeds up everything that uses game time: physics, belts, feeders.
    void ApplyTime()
    {
        Time.timeScale = paused ? 0f : speed;
        pauseLabel.text = paused ? "Resume (Space)" : "Pause (Space)";
        speedLabel.text = $"Speed {speed:0.00}x";
    }

    void UpdateStats()
    {
        statsText.text =
            "<b>PRODUCTS</b>\n" +
            $"On the line   {Product.All.Count}\n" +
            $"Spawned       {Product.Spawned}\n" +
            $"Delivered     <color=#55FF77>{Product.Delivered}</color>\n" +
            $"Dropped       <color=#FF7766>{Product.Dropped}</color>\n" +
            $"Conveyors     {Conveyor.All.Count}" +
            (saver != null && Time.unscaledTime - saver.MessageTime < 3f
                ? $"\n<color=#7FD4FF>{saver.Message}</color>" : "") +
            (paused ? "\n<color=#FF9E26><b>PAUSED</b></color>" : "");
    }
}