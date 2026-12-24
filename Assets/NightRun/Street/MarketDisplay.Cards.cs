using ShotgunNeko.Contracts;
using UnityEngine;
using UnityEngine.UI;

namespace ShotgunNeko.Night
{
    public sealed partial class MarketDisplay
    {
        RectTransform exchangeBox;
        Text exchangeCaption;

        void BuildExchange()
        {
            exchangeBox = OptionButton("Swap offer",modal,328,-508,304,42,"",null);
            exchangeCaption = exchangeBox.GetComponentInChildren<Text>();
            exchangeBox.gameObject.SetActive(false);
        }

        void DrawExchange(UpgradeOffer offer)
        {
            if (!city || !city.Run.CanExchange || !exchangeBox) return;
            exchangeBox.gameObject.SetActive(true);
            exchangeCaption.text = $"Q   다시 뽑기    /    교환권 {city.Run.Tickets}장";
            exchangeCaption.color = mint;
            exchangeBox.GetComponent<MarketChoice>().Bind(() => city.Run.TryExchangeOffer(offer.Id));
        }

        RectTransform timingBar, timingNeedle;
        Text beatLabel;
        Image beatZone;
        float triggeredAt = -20f;
        UpgradeKind triggeredPower;
        static readonly string[] Stamps = { "0/3", "1/3", "2/3" };

        UpgradeCard BuildCard(int index)
        {
            float centerX = (index - (upgradeCards.Length - 1) * .5f) * (CardWidth + CardGap);
            var panel = Panel($"Upgrade card {index+1}", modal, MID, centerX - CardWidth*.5f, -174, CardWidth, 282, FieldBlue);
            panel.GetComponent<Image>().raycastTarget = true;
            var choice = panel.gameObject.AddComponent<MarketChoice>();
            choice.Highlight(new Color32(34,77,89,255));
            var border = panel.gameObject.AddComponent<Outline>();
            border.effectColor = new Color32(84,124,138,220);
            border.effectDistance = new(1,-1);
            var trim = Panel("Card rule",panel,TL,0,-4,CardWidth,4,Paper).GetComponent<Image>();
            var badge = Panel("Key cap",panel,TL,14,-45,30,28,Toasted);
            Label("Shortcut",badge,BL,0,0,30,28,(index+1).ToString(),18,TextAnchor.MiddleCenter).color=Midnight;
            var category = Label("Card group",panel,TR,-161,-42,144,24,"",15,TextAnchor.MiddleRight);
            var icon = Rect("Upgrade icon",panel,new(.5f,1f),new(.5f,1f),new(-48,-116),new(48,-20)).gameObject.AddComponent<Image>();
            icon.preserveAspect=true;
            icon.raycastTarget=false;
            var name = Label("Upgrade name",panel,TL,10,-153,CardWidth-20,35,"",23,TextAnchor.MiddleCenter,true);
            name.color = Paper;
            var detail = Label("Upgrade effect",panel,TL,10,-224,CardWidth-20,68,"",17,TextAnchor.MiddleCenter);
            detail.horizontalOverflow=HorizontalWrapMode.Wrap;
            var footer = Panel("Card footer",panel,BL,0,0,CardWidth,43,new Color32(3,21,35,117));
            var note = Label("Build note",footer,BL,8,0,CardWidth-16,43,"",15,TextAnchor.MiddleCenter);
            return new UpgradeCard { panel=panel, icon=icon, trim=trim, number=badge.GetComponent<Image>(),
                button=choice, name=name, detail=detail, family=category, note=note };
        }

        void StyleCard(UpgradeCard card, UpgradeOption option, int level)
        {
            (string family, Color32 color) = option.Group switch
            {
                UpgradeGroup.Movement => ("이동", new Color32(138,214,255,255)),
                UpgradeGroup.Survival => ("생존", new Color32(255,151,152,255)),
                UpgradeGroup.Rope => ("로프", (Color32)mint),
                UpgradeGroup.Reload => ("장전", new Color32(210,182,255,255)),
                _ => ("화력", Toasted)
            };
            card.trim.color = card.number.color = card.family.color = color;
            card.family.text = family;
            card.note.color = color;
            string pair = OwnedPartner(option.Kind);
            if (level > 0)
            {
                card.family.text = $"{family}  ×{level+1}";
                if (option.Kind == UpgradeKind.ScrapDomino)
                {
                    var (radius, damage) = ScrapDomino.BurstAtRank(level+1);
                    card.note.text=$"강화 후 반경 {radius:0.##}m   ·   피해 {damage}";
                }
                else if (option.Kind == UpgradeKind.RoofLanding)
                {
                    var (radius, duration) = AlleyPlayer.RoofLandingAtRank(level+1);
                    card.note.text=$"강화 후 반경 {radius:0.##}m   ·   {duration:0.##}초";
                }
                else card.note.text=$"최대 {player.Capacity}발에서 {player.Capacity+option.Amount}발로";
            }
            else if (pair != null) card.note.text="보유 중인 " + pair + " 연계";
            else card.note.text = option.Kind switch
            {
                UpgradeKind.CloudStep => "공중 처치로 탄 회수 시 충전",
                UpgradeKind.AirFireworks => "1초 안에 발사   ·   반경 3.4m",
                UpgradeKind.KickRipple or UpgradeKind.KickPump => "일반 기계에 Shift 꾹",
                UpgradeKind.WallKick => "벽 근처에서 Space",
                UpgradeKind.BeatReload => "한 발 장전마다 한 번 도전",
                UpgradeKind.FishStamp => "한 발에 도장 한 개",
                UpgradeKind.MagazineCapacity => $"최대 {player.Capacity}발에서 {player.Capacity+option.Amount}발로",
                UpgradeKind.RoofLanding => "높이 2.8m 이상에서 착지",
                UpgradeKind.ScrapDomino => "첫 충격파와 한 번의 연쇄",
                UpgradeKind.LastShell => "탄창에 한 발 남을 때 발동",
                UpgradeKind.AlleyBilliards => "벽 뒤의 기계도 노려 봐",
                UpgradeKind.DoubleClack => "빈 탄창에서 자동 발동",
                _ => "구역마다 한 번"
            };
        }

        string OwnedPartner(UpgradeKind kind)
        {
            bool Has(UpgradeKind k) => player.GetUpgradeLevel(k) > 0;
            return kind switch
            {
                UpgradeKind.CloudStep or UpgradeKind.WallKick when Has(UpgradeKind.RoofLanding) => "옥상에서 냥착륙",
                UpgradeKind.RoofLanding when Has(UpgradeKind.CloudStep) => "구름 발판",
                UpgradeKind.RoofLanding or UpgradeKind.AirFireworks when Has(UpgradeKind.WallKick) => "벽차기",
                UpgradeKind.WallKick or UpgradeKind.KickPump when Has(UpgradeKind.AirFireworks) => "공중 폭죽",
                UpgradeKind.KickRipple or UpgradeKind.AirFireworks when Has(UpgradeKind.KickPump) => "냥펀치 펌프",
                UpgradeKind.KickPump when Has(UpgradeKind.KickRipple) => "발차기 파동",
                UpgradeKind.BeatReload or UpgradeKind.DoubleClack when Has(UpgradeKind.MagazineCapacity) => "장탄수 증가",
                UpgradeKind.MagazineCapacity when Has(UpgradeKind.BeatReload) => "박자 장전",
                UpgradeKind.MagazineCapacity when Has(UpgradeKind.DoubleClack) => "쌍철컥",
                UpgradeKind.FishStamp when Has(UpgradeKind.AlleyBilliards) => "골목 당구",
                UpgradeKind.AlleyBilliards when Has(UpgradeKind.FishStamp) => "생선 도장",
                UpgradeKind.AlleyBilliards or UpgradeKind.LastShell when Has(UpgradeKind.ScrapDomino) => "고철 도미노",
                UpgradeKind.ScrapDomino when Has(UpgradeKind.LastShell) => "탄창 바닥 긁기",
                _ => null
            };
        }

        void BuildPowerMeter()
        {
            timingBar=Panel("Beat reload",ammoPanel,BR,-251,13,139,32,ink);
            beatLabel=Label("Beat key",timingBar,BL,3,1,26,29,"R",17,TextAnchor.MiddleCenter);
            Panel("Beat track",timingBar,BL,32,12,96,8,FieldBlue);
            beatZone=Panel("Beat zone",timingBar,BL,32+96*AlleyPlayer.BeatFrom,11,
                96*(AlleyPlayer.BeatUntil-AlleyPlayer.BeatFrom),10,mint).GetComponent<Image>();
            timingNeedle=Panel("Beat hand",timingBar,BL,31,6,3,20,Paper);
            timingBar.gameObject.SetActive(false);
        }

        void RecordPower(string message)
        {
            switch (message)
            {
                case "공중 폭죽!":
                    triggeredPower=UpgradeKind.AirFireworks;
                    if (player.LastFireworkHits>0) Toast($"공중 폭죽   ·   주변 {player.LastFireworkHits}기 명중!");
                    break;
                case "CloudStep": triggeredPower=UpgradeKind.CloudStep; break;
                case "KickRipple": triggeredPower=UpgradeKind.KickRipple; break;
                case "FishStamp": triggeredPower=UpgradeKind.FishStamp; break;
                case "BeatReload": triggeredPower=UpgradeKind.BeatReload; Toast("박자 장전 성공!"); break;
                case "생선 도장 · 체력 +1": Toast(message); return;
                default: return;
            }
            triggeredAt = Time.time;
        }

        void TrackPowers()
        {
            bool visible = player.ShowingReload && player.GetUpgradeLevel(UpgradeKind.BeatReload)>0;
            if (timingBar.gameObject.activeSelf != visible)
            {
                if (!visible) beatLabel.color = Color.white;
                timingBar.gameObject.SetActive(visible);
            }
            if (visible)
            {
                timingNeedle.anchoredPosition = new(32+96*player.ReloadProgress,16);
                beatLabel.color = player.BeatReady ? mint : player.CanBeatReload ? Paper : SkyInk;
                beatZone.color = player.CanBeatReload ? mint : new Color32(68,85,101,255);
            }
            if (player.GetUpgradeLevel(UpgradeKind.FishStamp)>0)
                ownedUpgrades[(int)UpgradeKind.FishStamp].count.text = Stamps[player.FishStamps];
            if (player.GetUpgradeLevel(UpgradeKind.CloudStep)>0)
                ownedUpgrades[(int)UpgradeKind.CloudStep].count.text = player.CloudAvailable ? "1" : "0";
            for (int i = (int)UpgradeKind.CloudStep; i < ownedUpgrades.Length; i++)
            {
                var icon = ownedUpgrades[i].hud;
                if (!icon.gameObject.activeSelf) continue;
                float pop = i==(int)triggeredPower ? 1-Mathf.Clamp01((Time.time-triggeredAt)/.3f) : 0f;
                icon.localScale = Vector3.one * (1f+.22f*pop*pop);
            }
        }
    }
}
