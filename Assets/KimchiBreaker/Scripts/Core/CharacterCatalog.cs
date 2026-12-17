namespace KimchiBreaker.Core
{
    /// <summary>캐릭터 한 명의 고정 정보.</summary>
    public sealed class CharacterProfile
    {
        internal CharacterProfile(string id, string displayName, string description, float height, uint accentRgb)
        {
            Id = id;
            DisplayName = displayName;
            Description = description;
            Height = height;
            AccentRgb = accentRgb;
        }

        /// <summary>에셋 이름(모델/텍스처 파일 이름).</summary>
        public string Id { get; }

        public string DisplayName { get; }

        public string Description { get; }

        /// <summary>모델 키(미터).</summary>
        public float Height { get; }

        /// <summary>대표 색(0xRRGGBB).</summary>
        public uint AccentRgb { get; }
    }

    /// <summary>
    /// 캐릭터 목록. 플레이어가 고를 수 있는 캐릭터의 번호(0부터)는 네트워크로 전송되므로
    /// 순서를 바꾸지 말고 새 캐릭터는 뒤에 추가한다.
    /// </summary>
    public static class CharacterCatalog
    {
        static readonly CharacterProfile[] s_Playable =
        {
            new CharacterProfile("granny", "김장 할머니", "뽀글 파마 + 꽃조끼 + 몸빼. 김장 숙련자.", 1.42f, 0xF2C14E),
            new CharacterProfile("visor", "부녀회장 아줌마", "거대 썬캡 + 형광 등산복. 챙이 시선 방향을 알려 준다.", 1.471f, 0x4EA8DE),
            new CharacterProfile("uncle", "난닝구 삼촌", "민머리 + 이마 수건 + 난닝구 배.", 1.558f, 0x6BBF59),
            new CharacterProfile("soldier", "휴가 나온 군인 아들", "까까머리 + 깔깔이 + 츄리닝. 각 잡힌 광클.", 1.584f, 0x8A9A5B),
            new CharacterProfile("hoodie", "끌려온 중2 손주", "후드 + 한쪽 이어폰. 기본 표정이 '아 왜요...'.", 1.494f, 0x9B7EDE),
            new CharacterProfile("curler", "구루프 며느리", "구루프 + 체크 앞치마.", 1.49f, 0xE07A9B),
        };

        /// <summary>추첨 담당 NPC.</summary>
        public static readonly CharacterProfile Warrior =
            new CharacterProfile("warrior", "김치전사", "추첨 담당 밈 캐릭터. 배추잎 망토 + 선글라스.", 1.624f, 0xC0392B);

        /// <summary>플레이어가 고를 수 있는 캐릭터 수.</summary>
        public static int PlayableCount => s_Playable.Length;

        public static bool IsValid(int index) => index >= 0 && index < s_Playable.Length;

        /// <summary>번호에 해당하는 캐릭터. 범위를 벗어나면 0번을 돌려준다(예외를 내지 않는다).</summary>
        public static CharacterProfile Get(int index) => s_Playable[IsValid(index) ? index : 0];

        /// <summary>표정 아틀라스 칸 수(가로 4 x 세로 2).</summary>
        public const int ExpressionColumns = 4;

        public const int ExpressionRows = 2;
    }

    /// <summary>표정. 값은 표정 아틀라스의 칸 번호(왼쪽 위부터 가로 순서).</summary>
    public enum Expression : byte
    {
        Neutral = 0,
        Laugh = 1,
        Angry = 2,
        Surprised = 3,
        Focus = 4,
        Excited = 5,
        Sneeze = 6,
        Blink = 7,
    }
}
