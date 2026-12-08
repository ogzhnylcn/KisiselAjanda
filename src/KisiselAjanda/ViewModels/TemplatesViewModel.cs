using System.Collections.ObjectModel;
using System.Windows.Input;
using KisiselAjanda.Data;
using KisiselAjanda.Models;

namespace KisiselAjanda.ViewModels;

public class TemplatesViewModel : ObservableObject
{
    private readonly AjandaRepository _repo;
    private readonly Action<NoteTemplate> _useTemplateCallback;
    private readonly Action _addTemplateCallback;

    public ObservableCollection<NoteTemplate> Templates { get; } = new();

    public ICommand UseTemplateCommand { get; }
    public ICommand AddTemplateCommand { get; }
    public ICommand DeleteTemplateCommand { get; }

    public TemplatesViewModel(
        AjandaRepository repo,
        Action<NoteTemplate> useTemplateCallback,
        Action addTemplateCallback)
    {
        _repo = repo;
        _useTemplateCallback = useTemplateCallback;
        _addTemplateCallback = addTemplateCallback;

        UseTemplateCommand = new RelayCommand<NoteTemplate>(t => { if (t != null) _useTemplateCallback(t); });
        AddTemplateCommand = new RelayCommand(() => _addTemplateCallback());
        DeleteTemplateCommand = new RelayCommand<NoteTemplate>(t =>
        {
            if (t == null) return;
            var confirm = System.Windows.MessageBox.Show(
                $"\"{t.Name}\" şablonu kalıcı olarak silinsin mi?",
                "Şablonu Sil", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question);
            if (confirm != System.Windows.MessageBoxResult.Yes) return;
            _repo.DeleteTemplate(t.Id);
            Refresh();
        });

        Refresh();
    }

    public void Refresh()
    {
        Templates.Clear();
        foreach (var t in _repo.GetAllTemplates())
            Templates.Add(t);
    }
}
