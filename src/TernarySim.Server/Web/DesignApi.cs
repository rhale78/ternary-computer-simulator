using TernarySim.Circuits;
using TernarySim.Server.Circuits;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Web;

/// <summary>Read-only endpoints about the circuit. They never need the machine thread.</summary>
public static class DesignApi
{
    private const int MaxNames = 2000;

    public static void Map(WebApplication app, Func<CellCatalog> catalog, ITransistorSource transistors, Func<DesignDto> design)
    {
        app.MapGet("/api/design", () => Results.Json(design(), WireJson.Default.DesignDto));
        app.MapGet("/api/cells", (string? names) =>
        {
            CellCatalog present = catalog();
            List<CellDto> cells = new List<CellDto>();
            foreach (string name in (names ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Distinct().Take(MaxNames))
            {
                CellDto? cell = present.Describe(name);
                if (cell is not null)
                {
                    cells.Add(cell);
                }
            }
            return Results.Json(cells, WireJson.Default.ListCellDto);
        });
        app.MapGet("/api/cells/{name}/transistors", (string name) =>
        {
            CellDef? cell = catalog().TryGet(name);
            TransistorDto? drawing = cell is null ? null : transistors.Describe(cell);
            return drawing is null
                ? Problem(StatusCodes.Status404NotFound, $"There is no transistor circuit for '{name}'.")
                : Results.Json(drawing, WireJson.Default.TransistorDto);
        });
        app.MapGet("/api/find", (string? q) => Results.Json(catalog().Find(q ?? ""), WireJson.Default.FindResultArray));
    }

    public static IResult Problem(int status, string text)
    {
        return Results.Json(new ErrorDto(text), WireJson.Default.ErrorDto, null, status);
    }
}
