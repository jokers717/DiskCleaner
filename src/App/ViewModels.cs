using System.ComponentModel;
using DiskCleaner.Core;

namespace DiskCleaner.App
{
    public class ResidueRow : INotifyPropertyChanged
    {
        private bool _isSelected;

        public ResidueRow(ResidueItem item)
        {
            Item = item;
        }

        public ResidueItem Item { get; private set; }

        public bool IsSelected
        {
            get { return _isSelected; }
            set
            {
                if (_isSelected == value) return;
                _isSelected = value;
                PropertyChangedEventHandler handler = PropertyChanged;
                if (handler != null) handler(this, new PropertyChangedEventArgs("IsSelected"));
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
    }
}
