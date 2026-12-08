using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using KisiselAjanda.Data;
using KisiselAjanda.Models;

namespace KisiselAjanda.ViewModels;

public class TrashViewModel : ObservableObject
{
    private readonly AjandaRepository _repo;

    public ObservableCollection<TrashEntry> Entries { get; } = new();

    public ICommand RestoreCommand { get; }
    public ICommand PermanentDeleteCommand { get; }
    public ICommand EmptyTrashCommand { get; }

    public TrashViewModel(AjandaRepository repo)
    {
        _repo = repo;

        RestoreCommand = new RelayCommand<TrashEntry>(entry =>
        {
            if (entry == null) return;
            _repo.RestoreTrashEntry(entry.Id, entry.EntityType);
            Refresh();
        });

        PermanentDeleteCommand = new RelayCommand<TrashEntry>(entry =>
        {
            if (entry == null) return;
            var res = System.Windows.MessageBox.Show(
                $"\"{entry.Title}\" kalıcı olarak silinecek ve geri alınamayacak. Devam edilsin mi?",
                "Kalıcı Silme", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (res == MessageBoxResult.Yes)
            {
                _repo.PermanentDeleteTrashEntry(entry.Id, entry.EntityType);
                Refresh();
            }
        });

        EmptyTrashCommand = new RelayCommand(() =>
        {
            if (Entries.Count == 0) return;
            var res = System.Windows.MessageBox.Show(
                "Çöp kutusundaki tüm öğeler kalıcı olarak silinecek. Emin misiniz?",
                "Çöp Kutusunu Boşalt", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (res == MessageBoxResult.Yes)
            {
                _repo.EmptyTrash();
                Refresh();
            }
        });

        Refresh();
    }

    public void Refresh()
    {
        Entries.Clear();
        foreach (var item in _repo.GetTrashEntries())
            Entries.Add(item);
    }
}
