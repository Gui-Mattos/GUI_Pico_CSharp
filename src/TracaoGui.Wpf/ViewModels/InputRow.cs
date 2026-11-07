namespace TracaoGui.Wpf.ViewModels;

/// <summary>Uma entrada digital da Pico na tela (sensor de referência, fins de curso, emergência).</summary>
public sealed class InputRow : ObservableObject
{
    private readonly string _onText;
    private readonly string _offText;
    private readonly Tone _onTone;
    private readonly Tone _offTone;
    private bool _active;

    public InputRow(string name, string detail, string onText, string offText, Tone onTone, Tone offTone)
    {
        Name = name;
        Detail = detail;
        _onText = onText;
        _offText = offText;
        _onTone = onTone;
        _offTone = offTone;
    }

    public string Name { get; }
    public string Detail { get; }

    public bool Active
    {
        get => _active;
        set
        {
            if (Set(ref _active, value))
            {
                OnPropertyChanged(nameof(ValueText));
                OnPropertyChanged(nameof(Bit));
                OnPropertyChanged(nameof(Tone));
            }
        }
    }

    public string ValueText => _active ? _onText : _offText;
    public string Bit => _active ? "1" : "0";
    public Tone Tone => _active ? _onTone : _offTone;
}
