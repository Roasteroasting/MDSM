using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using MDSM.Inventories;

namespace MDSM.Persistence;

// JSON is used only for small extensible state records, never bulk blocks/light.
internal static class StreamingJson
{
    internal static readonly JsonSerializerOptions Options=Create();
    private static JsonSerializerOptions Create()
    {
        var options=new JsonSerializerOptions{IncludeFields=true,IgnoreReadOnlyProperties=true,MaxDepth=32};
        options.Converters.Add(new BlockConverter());options.Converters.Add(new ItemConverter());options.Converters.Add(new SackConverter());options.Converters.Add(new StackConverter());return options;
    }
    internal static byte[] Encode<T>(T value)=>JsonSerializer.SerializeToUtf8Bytes(value,Options);
    internal static T Decode<T>(byte[] bytes)
    {
        try
        {
            T value=JsonSerializer.Deserialize<T>(bytes,Options)??throw new InvalidDataException("Missing streamed state.");
            if(value is MDSM.Worlds.Streaming.ChunkGameplay chunk && chunk.Drops!=null)
                for(int i=0;i<chunk.Drops.Length;i++)
                {
                    var drop=chunk.Drops[i];
                    var item=WorldSerializer.MigrateSavedItem(drop.State.Item);
                    if(item!=drop.State.Item)chunk.Drops[i]=drop with{State=drop.State with{Item=item}};
                }
            return value;
        }
        catch(Exception e)when(e is JsonException or ArgumentException or OverflowException){throw new InvalidDataException("Invalid streamed state.",e);}
    }
    private static ItemId ReadItem(JsonElement value)=>value.ValueKind==JsonValueKind.Null?default:WorldSerializer.MigrateSavedItem(value.ValueKind==JsonValueKind.Object?new(value.GetProperty("Value").GetInt32()):value.ValueKind==JsonValueKind.Number?new(value.GetInt32()):MDSM.ContentModel.RuntimeContent.ResolveItem(new(value.GetString())));
    private static void WriteItem(Utf8JsonWriter writer,ItemId value){if(value.Value==0)writer.WriteNullValue();else writer.WriteStringValue(MDSM.ContentModel.RuntimeContent.Key(value).Value);}
    private sealed class ItemConverter:JsonConverter<ItemId>
    {
        public override ItemId Read(ref Utf8JsonReader reader,Type type,JsonSerializerOptions options){using var doc=JsonDocument.ParseValue(ref reader);return ReadItem(doc.RootElement);}
        public override void Write(Utf8JsonWriter writer,ItemId value,JsonSerializerOptions options)=>WriteItem(writer,value);
    }
    private sealed class BlockConverter:JsonConverter<MDSM.Worlds.BlockType>
    {
        public override MDSM.Worlds.BlockType Read(ref Utf8JsonReader reader,Type type,JsonSerializerOptions options)=>reader.TokenType==JsonTokenType.Number?(MDSM.Worlds.BlockType)reader.GetInt32():MDSM.ContentModel.RuntimeContent.ResolveBlock(new(reader.GetString()));
        public override void Write(Utf8JsonWriter writer,MDSM.Worlds.BlockType value,JsonSerializerOptions options)=>writer.WriteStringValue(MDSM.ContentModel.RuntimeContent.Key(value).Value);
    }
    private sealed class SackConverter:JsonConverter<SackContents>
    {
        public override SackContents Read(ref Utf8JsonReader reader,Type type,JsonSerializerOptions options)
        {
            if(reader.TokenType==JsonTokenType.Null)return null;
            var entries=JsonSerializer.Deserialize<ItemStack[]>(ref reader,options);
            return entries==null?null:SackContents.FromEntries(entries);
        }
        public override void Write(Utf8JsonWriter writer,SackContents value,JsonSerializerOptions options)
        {
            if(value==null||value.IsEmpty){writer.WriteNullValue();return;}
            writer.WriteStartArray();
            for(int i=0;i<value.Count;i++)JsonSerializer.Serialize(writer,value[i],options);
            writer.WriteEndArray();
        }
    }
    private sealed class StackConverter:JsonConverter<ItemStack>
    {
        public override ItemStack Read(ref Utf8JsonReader reader,Type type,JsonSerializerOptions options)
        {
            using var doc=JsonDocument.ParseValue(ref reader);var p=doc.RootElement;
            int count=p.GetProperty("count").GetInt32();if(count==0)return default;
            string name=p.TryGetProperty("name",out var np)&&np.ValueKind==JsonValueKind.String?np.GetString():null;
            Guid pair=p.TryGetProperty("pair",out var pp)&&pp.ValueKind==JsonValueKind.String?pp.GetGuid():Guid.Empty;
            SackContents sack=null;
            if(p.TryGetProperty("sack",out var sp)&&sp.ValueKind==JsonValueKind.Array)
            {
                var items=new ItemStack[sp.GetArrayLength()];int idx=0;
                foreach(var el in sp.EnumerateArray())items[idx++]=JsonSerializer.Deserialize<ItemStack>(el.GetRawText(),options);
                sack=SackContents.FromEntries(items);
            }
            return new(WorldSerializer.MigrateSavedItem(ReadItem(p.GetProperty("item"))),count,p.GetProperty("durability").GetInt32(),p.GetProperty("instance").GetGuid(),name,sack,pair);
        }
        public override void Write(Utf8JsonWriter writer,ItemStack value,JsonSerializerOptions options)
        {
            writer.WriteStartObject();writer.WritePropertyName("item");WriteItem(writer,value.Item);writer.WriteNumber("count",value.Count);writer.WriteNumber("durability",value.Durability);writer.WriteString("instance",value.InstanceId);
            if(value.CustomName!=null)writer.WriteString("name",value.CustomName);
            if(value.PairId!=Guid.Empty)writer.WriteString("pair",value.PairId);
            if(value.Sack is { IsEmpty: false } sack){writer.WritePropertyName("sack");writer.WriteStartArray();for(int i=0;i<sack.Count;i++)Write(writer,sack[i],options);writer.WriteEndArray();}
            writer.WriteEndObject();
        }
    }
}
