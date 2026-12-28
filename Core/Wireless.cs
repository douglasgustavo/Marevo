using Windows.Devices.Enumeration;

namespace Marevo.Core;

/// <summary>Carga dos aparelhos Bluetooth que contam ao Windows quanto têm de bateria.</summary>
static class Wireless
{
    const string Level = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2", Connected = "{83DA6326-97A6-4088-9453-A1923F573B29} 15";

    public static async Task<List<(string Name, int Level)>> ReadAsync()
    {
        try
        {
            var all = await DeviceInformation.FindAllAsync("System.Devices.DeviceInstanceId:~<\"BTH\"", new[] { Level, Connected }, DeviceInformationKind.Device);
            return all.Where(d => d.Properties.GetValueOrDefault(Level) is byte and <= 100 && d.Properties.GetValueOrDefault(Connected) is not false)
                .GroupBy(d => d.Name).Select(g => (g.Key, (int)(byte)g.First().Properties[Level])).ToList();
        }
        catch (Exception ex) { Data.Log(ex); return new(); }
    }
}
