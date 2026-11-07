namespace TracaoGui.Core.Results;

/// <summary>Onde os ensaios concluídos ficam gravados (banco SQLite; o CSV antigo implementa o mesmo contrato).</summary>
public interface IResultsStore
{
    /// <summary>Pasta mostrada ao operador ("Abrir pasta").</summary>
    string Folder { get; }

    /// <summary>Arquivo principal, para mensagens de erro.</summary>
    string Location { get; }

    void Append(TestRecord r);

    /// <summary>Ensaios a partir de <paramref name="since"/>, os mais recentes até <paramref name="max"/>, em ordem cronológica.</summary>
    IReadOnlyList<TestRecord> LoadSince(DateTime since, int max = 200);

    /// <summary>Regrava a marcação "perto da garra" (e, com ela, se o ensaio é válido).</summary>
    bool UpdateFlags(TestRecord r);
}
