using System;
using System.Globalization;
using Cysharp.Threading.Tasks;
using GhostHunter.Core.Steam;
using UnityEngine;
using UnityEngine.UI;

namespace GhostHunter.UI
{
    /// <summary>
    /// 로비 멤버 한 줄: 스팀 아바타(받기 전엔 이름 첫 글자) + 닉네임 + 상태(방장/준비 완료/대기 중).
    /// 상태는 색 대신 밝기로만 구분한다. 로비 씬의 비활성 템플릿을 LobbyController 가 복제해 쓴다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LobbyMemberEntry : MonoBehaviour
    {
        private static readonly Color OwnerColor = new(0.66f, 0.66f, 0.64f, 1f);
        private static readonly Color ReadyColor = new(0.96f, 0.95f, 0.92f, 1f);
        private static readonly Color WaitingColor = new(0.42f, 0.42f, 0.41f, 1f);

        [SerializeField] private RawImage _avatarImage;
        [SerializeField] private Text _avatarInitial;
        [SerializeField] private Text _nameText;
        [SerializeField] private Text _stateText;

        public void Bind(LobbyMemberInfo member, ISteamLobbyService lobby)
        {
            _nameText.text = member.DisplayName;

            if (member.IsOwner)
            {
                _stateText.text = "방장";
                _stateText.color = OwnerColor;
            }
            else if (member.IsReady)
            {
                _stateText.text = "준비 완료";
                _stateText.color = ReadyColor;
            }
            else
            {
                _stateText.text = "대기 중";
                _stateText.color = WaitingColor;
            }

            if (_avatarInitial != null)
            {
                _avatarInitial.text = Initial(member.DisplayName);
                _avatarInitial.enabled = true;
            }
            if (_avatarImage != null)
                _avatarImage.color = new Color(1f, 1f, 1f, 0f);

            LoadAvatarAsync(member.SteamId, lobby).Forget();
        }

        private static string Initial(string displayName)
        {
            if (string.IsNullOrWhiteSpace(displayName))
                return string.Empty;
            return StringInfo.GetNextTextElement(displayName.Trim()).ToUpperInvariant();
        }

        private async UniTaskVoid LoadAvatarAsync(ulong steamId, ISteamLobbyService lobby)
        {
            if (lobby == null)
                return;

            try
            {
                Texture2D texture = await lobby.GetAvatarAsync(steamId)
                    .AttachExternalCancellation(destroyCancellationToken);

                if (texture == null)
                    return;

                _avatarImage.texture = texture;
                _avatarImage.color = Color.white;
                if (_avatarInitial != null)
                    _avatarInitial.enabled = false;
            }
            catch (OperationCanceledException)
            {
                // 로비 갱신으로 이 엔트리가 파괴됐다. 정상 종료.
            }
        }
    }
}
