using System.Threading.Tasks;

namespace ServerPickerX.Services.Themes
{
    public interface IThemeService
    {
        Task SetDarkModeAsync(bool darkMode);
    }
}
