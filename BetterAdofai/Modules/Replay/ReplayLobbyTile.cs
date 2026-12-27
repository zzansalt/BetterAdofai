using System;
using BetterAdofai.Core;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace BetterAdofai.Modules.Replay
{
    [ModulePatch(typeof(ReplayModule))]
    [HarmonyPatch(typeof(scnLevelSelect), "Start")]
    internal static class ReplayLobbyStartPatch
    {
        private static void Postfix(scnLevelSelect __instance)
        {
            ReplayLobbyTile.TrySpawn(__instance);
        }
    }

    [ModulePatch(typeof(ReplayModule))]
    [HarmonyPatch(typeof(scrController), "OnLandOnPortal")]
    internal static class ReplayLobbyPortalPatch
    {
        private static bool Prefix(scrPlanet planetThatWon, Portal portalDestination, string portalArguments)
        {
            if (string.Equals(portalArguments, ReplayLobbyTile.PortalArgument, StringComparison.Ordinal))
            {
                ReplayLobbyTile.OnPortalEntered(planetThatWon);
                return false;
            }

            return true;
        }
    }

    /// <summary>
    /// 메인 시작 화면(scnLevelSelect)에 Together / TUF 모드처럼 전용 리플레이 포털 타일을 배치합니다.
    /// 기존 바닐라 타일 및 타 모드 타일과 겹치지 않는 인접 빈 그리드 좌표를 자동 탐색합니다.
    /// </summary>
    internal static class ReplayLobbyTile
    {
        public const string PortalArgument = "BetterAdofai_ReplayHub";
        private const string TileObjectName = "BetterAdofai_ReplayPortalTile";
        private const string LabelObjectName = "BetterAdofai_ReplayPortalLabel";

        // 후보 오프셋 (editorFloor 기준 타일 그리드 단위): (0, +1)의 오른쪽 한 칸인 (+1, +1)을 1순위로 배치
        private static readonly Vector2[] CandidateOffsets =
        {
            new Vector2(1f, 1f),
            new Vector2(1f, 2f),
            new Vector2(0f, 1f),
            new Vector2(-1f, 1f),
            new Vector2(2f, 1f),
            new Vector2(1f, 0f),
            new Vector2(-1f, 0f),
            new Vector2(0f, -1f),
            new Vector2(2f, 0f),
            new Vector2(-2f, 0f),
            new Vector2(0f, 2f)
        };

        private static GameObject _spawnedTile;
        private static GameObject _spawnedLabel;
        private static float _reenterCooldownUntil;

        public static void TrySpawn(scnLevelSelect levelSelect)
        {
            DestroyExisting();

            var settings = ReplayModule.CurrentSettings;
            if (!ReplayModule.IsModuleActive || settings == null || !settings.ShowLobbyTile || levelSelect == null)
            {
                return;
            }

            GameObject templateFloorObj = levelSelect.editorFloor;
            if (templateFloorObj == null)
            {
                return;
            }

            try
            {
                float tileStep = DetectTileStep(templateFloorObj.transform.position);
                Vector3 anchorPos = templateFloorObj.transform.position;
                Vector3 targetPos = FindFreeAdjacentPosition(anchorPos, tileStep);

                _spawnedTile = UnityEngine.Object.Instantiate(
                    templateFloorObj,
                    targetPos,
                    templateFloorObj.transform.rotation,
                    templateFloorObj.transform.parent);
                _spawnedTile.name = TileObjectName;
                _spawnedTile.SetActive(true);

                var floor = _spawnedTile.GetComponent<scrFloor>();
                if (floor != null)
                {
                    floor.isportal = true;
                    floor.levelnumber = Portal.EditorScene;
                    floor.arguments = PortalArgument;
                    floor.isLandable = true;
                    floor.startPos = targetPos;
                    try
                    {
                        floor.SetTileColor(new Color(0.45f, 0.56f, 1.0f, 1f));
                    }
                    catch
                    {
                        // Ignore optional tint failure.
                    }
                }

                // 라벨 복제 (editorText가 있으면 동일 스타일로 배치하되, 자동 번역 덮어쓰기 컴포넌트 제거)
                if (levelSelect.editorText != null)
                {
                    Vector3 textOffset = levelSelect.editorText.transform.position - templateFloorObj.transform.position;
                    _spawnedLabel = UnityEngine.Object.Instantiate(
                        levelSelect.editorText,
                        targetPos + textOffset,
                        levelSelect.editorText.transform.rotation,
                        levelSelect.editorText.transform.parent);
                    _spawnedLabel.name = LabelObjectName;
                    StripTextLocalizers(_spawnedLabel);
                    _spawnedLabel.SetActive(true);

                    ApplyLabelText(_spawnedLabel, Loc.T("replay.lobby_tile"));
                }
            }
            catch (Exception ex)
            {
                Main.ModEntry?.Logger.Warning($"[Replay] 메인 화면 포털 타일 생성 실패: {ex.Message}");
                DestroyExisting();
            }
        }

        public static void RefreshVisibility()
        {
            var settings = ReplayModule.CurrentSettings;
            bool shouldShow = ReplayModule.IsModuleActive && settings != null && settings.ShowLobbyTile;

            if (!shouldShow)
            {
                DestroyExisting();
                return;
            }

            if (_spawnedTile == null && ADOBase.isLevelSelect)
            {
                var ls = UnityEngine.Object.FindFirstObjectByType<scnLevelSelect>();
                if (ls != null)
                {
                    TrySpawn(ls);
                }
            }
            else if (_spawnedLabel != null)
            {
                ApplyLabelText(_spawnedLabel, Loc.T("replay.lobby_tile"));
            }
        }

        public static void DestroyExisting()
        {
            if (_spawnedTile != null)
            {
                UnityEngine.Object.Destroy(_spawnedTile);
                _spawnedTile = null;
            }

            if (_spawnedLabel != null)
            {
                UnityEngine.Object.Destroy(_spawnedLabel);
                _spawnedLabel = null;
            }
        }

        public static void OnPortalEntered(scrPlanet planet)
        {
            if (Time.unscaledTime < _reenterCooldownUntil)
            {
                return;
            }

            _reenterCooldownUntil = Time.unscaledTime + 0.5f;
            ReplayHubUI.Open();
        }

        public static void OnHubClosed()
        {
            _reenterCooldownUntil = Time.unscaledTime + 0.6f;
        }

        private static float DetectTileStep(Vector3 anchorPos)
        {
            var floors = UnityEngine.Object.FindObjectsByType<scrFloor>(FindObjectsSortMode.None);
            float nearest = float.MaxValue;

            for (int i = 0; i < floors.Length; i++)
            {
                var f = floors[i];
                if (f == null)
                {
                    continue;
                }

                float dist = Vector2.Distance(anchorPos, f.transform.position);
                if (dist > 0.35f && dist < nearest)
                {
                    nearest = dist;
                }
            }

            return nearest < 10f ? nearest : 1.5f;
        }

        private static Vector3 FindFreeAdjacentPosition(Vector3 anchorPos, float tileStep)
        {
            var floors = UnityEngine.Object.FindObjectsByType<scrFloor>(FindObjectsSortMode.None);
            float minClearance = tileStep * 0.55f;

            // 먼저 editorFloor 주변에서 기존 타일과 인접하면서도 겹치지 않는 위치를 찾습니다.
            for (int i = 0; i < CandidateOffsets.Length; i++)
            {
                Vector3 candidate = new Vector3(
                    anchorPos.x + CandidateOffsets[i].x * tileStep,
                    anchorPos.y + CandidateOffsets[i].y * tileStep,
                    anchorPos.z);

                if (!IsOccupied(candidate, floors, minClearance))
                {
                    return candidate;
                }
            }

            // 모든 기본 후보가 이미 타 모드 타일로 점유되어 있다면 바깥쪽으로 확장 탐색합니다.
            for (int ring = 2; ring <= 6; ring++)
            {
                Vector3 candidate = new Vector3(anchorPos.x, anchorPos.y + ring * tileStep, anchorPos.z);
                if (!IsOccupied(candidate, floors, minClearance))
                {
                    return candidate;
                }
            }

            return new Vector3(anchorPos.x + tileStep, anchorPos.y + tileStep, anchorPos.z);
        }

        private static bool IsOccupied(Vector3 pos, scrFloor[] floors, float minClearance)
        {
            for (int i = 0; i < floors.Length; i++)
            {
                var f = floors[i];
                if (f == null || !f.gameObject.activeInHierarchy)
                {
                    continue;
                }

                if (Vector2.Distance(pos, f.transform.position) < minClearance)
                {
                    return true;
                }
            }

            return false;
        }

        private static void StripTextLocalizers(GameObject labelObj)
        {
            if (labelObj == null)
            {
                return;
            }

            var behaviours = labelObj.GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = 0; i < behaviours.Length; i++)
            {
                var comp = behaviours[i];
                if (comp == null || comp is Text || comp is TMPro.TMP_Text || comp is Shadow || comp is Outline)
                {
                    continue;
                }

                string typeName = comp.GetType().Name;
                if (typeName.IndexOf("TextChanger", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    typeName.IndexOf("Localiz", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    typeName.IndexOf("Language", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    comp.enabled = false;
                    UnityEngine.Object.Destroy(comp);
                }
            }
        }

        private static void ApplyLabelText(GameObject labelObj, string text)
        {
            if (labelObj == null)
            {
                return;
            }

            var uiTexts = labelObj.GetComponentsInChildren<Text>(true);
            for (int i = 0; i < uiTexts.Length; i++)
            {
                uiTexts[i].text = text;
            }

            var tmpTexts = labelObj.GetComponentsInChildren<TMPro.TMP_Text>(true);
            for (int i = 0; i < tmpTexts.Length; i++)
            {
                tmpTexts[i].text = text;
            }
        }
    }
}
