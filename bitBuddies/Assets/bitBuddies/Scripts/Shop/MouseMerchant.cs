using BrainCloud.JSONHelper;
using Gameframework;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Setup for the child shop UI and logic.
/// </summary>
public class MouseMerchant : Shop
{
    [SerializeField] private ShopItem shopItemPrefab;
    [SerializeField] private TextMeshProUGUI GemBalanceText;
    [SerializeField] private TextMeshProUGUI MoneyBalanceText;
    [SerializeField] private Button AddMoreMoneyButton;

    private void OnEnable()
    {
        AddMoreMoneyButton.onClick.AddListener(OnAddMoreMoney);
    }

    public override void SetupShop()
    {
        var userInfo = BrainCloudManager.Instance.CurrentUserInfo;
        GemBalanceText.text = userInfo.Gems.ToString();
        if (userInfo.FakeMoney > 0)
        {
            MoneyBalanceText.text = $"${userInfo.FakeMoney:#,#}";
        }
        else
        {
            MoneyBalanceText.text = "$ 0";
        }

        if (ItemSpawnPoint.transform.childCount > 0)
            return;

        List<ShopInfo> shopItems = GameManager.Instance.ChildShopInfos;
        foreach (ShopInfo shopItem in shopItems)
        {
            var parentShopItem = Instantiate(shopItemPrefab, ItemSpawnPoint.transform);
            parentShopItem.Init(shopItem);
        }
    }

    protected override void OnDestroy()
    {
        base.OnDestroy();
        AddMoreMoneyButton.onClick.RemoveAllListeners();
    }

    private void OnAddMoreMoney()
    {
        var scriptData = new Dictionary<string, object>
        {
            { "increaseAmount", 10 }
        };

        BrainCloudManager.Client.ScriptService.RunScript(BitBuddiesConsts.AWARD_MONEY_SCRIPT_NAME,
                                                         scriptData.Serialize(),
                                                         BrainCloudManager.HandleSuccess("Awarded money successful", OnGetMoreMoneySuccess));
    }

    private void OnGetMoreMoneySuccess(string jsonResponse)
    {
        var data = jsonResponse.Deserialize("data", "response", "fakeDollarsMap");

        BrainCloudManager.Instance.CurrentUserInfo.UpdateFakeMoney(data.GetValue<int>("balance"));

        StateManager.Instance.RefreshScreen();
    }
}
