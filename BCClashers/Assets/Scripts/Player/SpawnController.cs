using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

[Serializable]
public class TroopTracker
{
    public EnemyTypes TroopType;
    public int SpawnedTroops;
    public int SpawnLimit;
    public SummonSelector SummonSelector;
}

public class SpawnController : MonoBehaviour
{
    public SpawnData SpawnData;
    public float OffsetY;
    
    private TroopAI _objectToSpawn;
    private List<SummonSelector> troopSelectorList = new List<SummonSelector>();
    [SerializeField]
    private List<TroopTracker> troopList = new List<TroopTracker>();
    [SerializeField]
    private TroopTracker _troopSelected;

    private float _cooldown = 1;
    private float _timer;

    private const string _targetTag = "Target";

    private void Start()
    {
        GameManager.Instance.SessionManager.UpdateBorderPosition(0);
    }

    // Update is called once per frame
    private void Update()
    {
        UpdateCooldownUI();
        // Pointer covers mouse, pen and touch, so this works on desktop and mobile
        Pointer pointer = Pointer.current;
        if (pointer != null && pointer.press.wasPressedThisFrame && _timer < Time.realtimeSinceStartup)
        {
            if (GameManager.Instance.IsInPlaybackMode) return;
            //Cant spawn more of this troop type
            if (_troopSelected.SpawnedTroops >= _troopSelected.SpawnLimit) return;
            
            RaycastHit rayInfo;
            var hit = Physics.Raycast(Camera.main.ScreenPointToRay(pointer.position.ReadValue()), out rayInfo);
            
            if (hit &&
                !EventSystem.current.IsPointerOverGameObject() &&
                rayInfo.collider.tag.Equals(_targetTag))
            {
                _timer = Time.realtimeSinceStartup + _cooldown;
                _objectToSpawn = SpawnData.GetTroop(_troopSelected.TroopType);
                Vector3 spawnPoint = rayInfo.point;
                spawnPoint.y += OffsetY;
                var troop = Instantiate(_objectToSpawn, spawnPoint, Quaternion.identity);
                troop.AssignToTeam(0);
                
                //Get the ID then Add it to the list and troop
                troop.EntityID = GameManager.Instance.GetNextTroopID();
                GameManager.Instance.InvaderIDs.Add(troop.EntityID);
                _troopSelected.SpawnedTroops++;
                _troopSelected.SummonSelector.UpdateSpawnNumber(_troopSelected.SpawnLimit - _troopSelected.SpawnedTroops);
                if (NetworkManager.Instance != null)
                {
                    NetworkManager.Instance.RecordTroopSpawn(spawnPoint, troop);    
                }
            }
        }
    }

    // Drives the radial deploy-cooldown overlay on every troop button (cooldown is global).
    private void UpdateCooldownUI()
    {
        float remaining = _timer > Time.realtimeSinceStartup ? (_timer - Time.realtimeSinceStartup) / _cooldown : 0f;
        for (int i = 0; i < troopSelectorList.Count; i++)
            if (troopSelectorList[i] != null) troopSelectorList[i].SetCooldown(remaining);
    }

    public void SetUpInvaders()
    {
        GameManager.Instance.InvaderTroopCount = 0;
        //Get our troop data that we can summon
        troopSelectorList = FindObjectsByType<SummonSelector>(FindObjectsSortMode.InstanceID).ToList();
        List<SpawnInfo> spawnList = GameManager.Instance.InvaderSpawnInfo;
        if (spawnList == null)
        {
            spawnList = GameManager.Instance.InvaderSpawnData.TestParameterList;
        }
        for (int i = 0; i < spawnList.Count; i++)
        {
            troopList.Add(new TroopTracker());
            troopList[i].SpawnLimit = spawnList[i].SpawnLimit;
            GameManager.Instance.InvaderTroopCount += troopList[i].SpawnLimit;
            troopList[i].TroopType = spawnList[i].TroopType;
        }
        
        //Applying the troop data to UI elements
        for (int i = 0; i < troopList.Count; ++i)
        {
            for (int t = 0; t < troopSelectorList.Count; ++t)
            {
                if (troopList[i].TroopType == troopSelectorList[t].EnemyTypeSelection)
                {
                    troopList[i].SummonSelector = troopSelectorList[t];
                    troopList[i].SummonSelector.UpdateSpawnNumber(troopList[i].SpawnLimit);
                }
            }
            if (troopList[i].TroopType == EnemyTypes.Grunt)
            {
                _troopSelected = troopList[i];
            }
        }
    }

    public void TroopChange(EnemyTypes troopChangedTo)
    {
        GameManager.Instance.SessionManager.UpdateBorderPosition((int) troopChangedTo);
        for (int i = 0; i < troopList.Count; ++i)
        {
            if (troopList[i].TroopType == troopChangedTo)
            {
                _troopSelected = troopList[i];
                return;
            }
        }
    }
}
