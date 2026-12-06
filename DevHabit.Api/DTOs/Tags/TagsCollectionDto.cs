using DevHabit.Api.DTOs.Common;

using Newtonsoft.Json;

namespace DevHabit.Api.DTOs.Tags;

public sealed record TagsCollectionDto : ICollectionResponse<TagDto>
{
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public List<LinkDto> Links { get; set; }

    public List<TagDto> Items { get; init; }
}