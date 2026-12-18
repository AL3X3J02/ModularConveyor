using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

/// Saves the layout (every conveyor, sorter, bin and feeder, plus the camera view) to a JSON file,
/// and loads it back. By default it also saves when the app closes and loads when it starts,
/// so people carry on where they left off.
public class LayoutSaver : MonoBehaviour
{
    public BuildController build;
    public OrbitCamera orbitCamera;

    [Tooltip("Load the saved layout automatically when the app starts.")]
    public bool loadOnStart = true;

    [Tooltip("Save automatically when the app closes (or when you stop Play mode in the editor).")]
    public bool saveOnQuit = true;

    public string fileName = "layout.json";

    /// The last thing that happened ("Saved 12 parts"), and when, for the UI to show briefly.
    public string Message { get; private set; } = "";
    public float MessageTime { get; private set; } = -100f;

    string FilePath => Path.Combine(Application.persistentDataPath, fileName);

    // What goes in the file. JsonUtility turns these classes into JSON text and back.
    [Serializable]
    public class PlacedItem
    {
        public string prefab;       // which prefab from the build list
        public Vector3 position;
        public Quaternion rotation;
        public bool[] railsOn;      // side rails switched off at turns stay off
    }

    [Serializable]
    public class CameraState
    {
        public Vector3 target;
        public float distance, yaw, pitch;
    }

    [Serializable]
    public class SaveData
    {
        public List<PlacedItem> items = new List<PlacedItem>();
        public CameraState camera;
    }

    void Start()
    {
        if (loadOnStart && File.Exists(FilePath)) Load();
    }

    void OnApplicationQuit()
    {
        if (saveOnQuit) Save();
    }

    void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null) return;
        if (kb.f5Key.wasPressedThisFrame) Save();
        if (kb.f9Key.wasPressedThisFrame) Load();
    }

    public void Save()
    {
        var data = new SaveData();

        foreach (Buildable placed in FindObjectsByType<Buildable>(FindObjectsSortMode.None))
        {
            // Skip the ghost (its scripts are switched off) and anything the build menu can't make.
            if (!placed.enabled || FindPrefab(placed.name) == null) continue;

            var item = new PlacedItem
            {
                prefab = placed.name,
                position = placed.transform.position,
                rotation = placed.transform.rotation,
            };

            Conveyor conveyor = placed.GetComponent<Conveyor>();
            if (conveyor != null && conveyor.sideRails != null)
            {
                item.railsOn = new bool[conveyor.sideRails.Length];
                for (int i = 0; i < item.railsOn.Length; i++)
                    item.railsOn[i] = conveyor.sideRails[i] != null && conveyor.sideRails[i].activeSelf;
            }

            data.items.Add(item);
        }

        if (orbitCamera != null)
        {
            data.camera = new CameraState
            {
                target = orbitCamera.target,
                distance = orbitCamera.distance,
                yaw = orbitCamera.yaw,
                pitch = orbitCamera.pitch,
            };
        }

        File.WriteAllText(FilePath, JsonUtility.ToJson(data, true));
        Show($"Saved {data.items.Count} parts");
    }

    public void Load()
    {
        if (!File.Exists(FilePath))
        {
            Show("Nothing saved yet");
            return;
        }

        SaveData data = JsonUtility.FromJson<SaveData>(File.ReadAllText(FilePath));
        if (data == null || data.items == null)
        {
            Show("The save file couldn't be read");
            return;
        }

        ClearScene();

        int loaded = 0;
        foreach (PlacedItem item in data.items)
        {
            GameObject prefab = FindPrefab(item.prefab);
            if (prefab == null) continue; // a prefab that has since been removed from the build list

            GameObject placed = Instantiate(prefab, item.position, item.rotation);
            placed.name = prefab.name;

            Conveyor conveyor = placed.GetComponent<Conveyor>();
            if (conveyor != null && conveyor.sideRails != null && item.railsOn != null)
                for (int i = 0; i < conveyor.sideRails.Length && i < item.railsOn.Length; i++)
                    if (conveyor.sideRails[i] != null) conveyor.sideRails[i].SetActive(item.railsOn[i]);

            loaded++;
        }
        Physics.SyncTransforms();

        if (orbitCamera != null && data.camera != null)
        {
            orbitCamera.target = data.camera.target;
            orbitCamera.distance = data.camera.distance;
            orbitCamera.yaw = data.camera.yaw;
            orbitCamera.pitch = data.camera.pitch;
        }

        Show($"Loaded {loaded} parts");
    }

    /// Removes every placed part and every product, for a fresh start.
    public void Clear()
    {
        ClearScene();
        Show("Cleared");
    }

    void ClearScene()
    {
        build.Stop(); // drop the ghost first, so it isn't left behind

        foreach (Buildable placed in FindObjectsByType<Buildable>(FindObjectsSortMode.None))
            Destroy(placed.gameObject);

        // Copy the list first: destroying a product removes it from Product.All while we loop.
        foreach (Product product in new List<Product>(Product.All))
            Destroy(product.gameObject);
    }

    GameObject FindPrefab(string prefabName)
    {
        foreach (GameObject prefab in build.conveyorPrefabs)
            if (prefab != null && prefab.name == prefabName) return prefab;
        return null;
    }

    void Show(string message)
    {
        Message = message;
        MessageTime = Time.unscaledTime;
        Debug.Log("[Layout] " + message + " (" + FilePath + ")");
    }
}
