using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace VinoAge.UI
{
    public class KeyboardKey : MonoBehaviour
    {
        public enum KeyType { Character, Backspace, Shift, Clear, Space, Next, Enter }

        public KeyType type;
        public string value;
        public Button button;
        public TMP_Text label;
    }
}
