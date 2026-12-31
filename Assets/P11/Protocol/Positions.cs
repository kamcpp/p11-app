// The positions in short and in color (P11 todo 2.14, kam: "use GK, MF, CMF, ... with colors from blue for GK, till the
// forwards RED, smialr to PES"), the web's positions.dart's.
namespace P11.Protocol
{
    public static class Positions
    {
        /// <summary>A role's code and its color, from the goalkeeper's blue to the forwards' red; an unknown role is its
        /// own words, gray.</summary>
        public static (string code, string color) Of(string roleId) => roleId switch
        {
            "goalkeeper" => ("GK", "#5AA2FF"),
            "center_back" => ("CB", "#2FC4EE"),
            "full_back" => ("FB", "#28D3B4"),
            "defensive_midfielder" => ("DMF", "#45DB79"),
            "central_midfielder" => ("CMF", "#A8E03C"),
            "attacking_midfielder" => ("AMF", "#FFC933"),
            "winger" => ("WF", "#FF8A3D"),
            "striker" => ("CF", "#FF5A5A"),
            _ => ((roleId ?? "").Replace('_', ' '), "#A9ADC6"),
        };
    }
}
