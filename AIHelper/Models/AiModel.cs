using Newtonsoft.Json;

namespace AIHelper.Models
{
    public sealed class AiModel
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Protocol { get; set; }

        [JsonIgnore]
        public string DisplayName
        {
            get
            {
                if (string.IsNullOrWhiteSpace(Name) || Name == Id) return Id ?? "";
                return Name + " (" + Id + ")";
            }
        }

        public AiModel Clone()
        {
            return new AiModel
            {
                Id = Id,
                Name = Name,
                Protocol = Protocol
            };
        }
    }
}
