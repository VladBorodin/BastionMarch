using UnityEngine;

namespace BastionMarch.Presentation.Visuals
{
    /// <summary>
    /// Visual resources for one stable module definition id.
    /// Contains no gameplay parameters or mutable module instance state.
    /// </summary>
    [CreateAssetMenu(
        fileName = "ModuleVisualProfile",
        menuName = "BastionMarch/Presentation/Module Visual Profile")]
    public sealed class ModuleVisualProfile : ScriptableObject
    {
        [SerializeField] private string _definitionId = string.Empty;
        [SerializeField] private Sprite _body;
        [SerializeField] private Sprite _equipment;
        [SerializeField] private Sprite _foreground;

        public string DefinitionId => _definitionId;
        public Sprite Body => _body;
        public Sprite Equipment => _equipment;
        public Sprite Foreground => _foreground;

        public bool IsValid =>
            !string.IsNullOrWhiteSpace(_definitionId) && _body != null;
    }
}
