using Avalonia.Controls;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;
using ServerPickerX.Helpers;
using ServerPickerX.Services.Loggers;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace ServerPickerX.Services.Themes
{
    public class ThemeService(ILoggerService _loggerService) : IThemeService
    {
#pragma warning disable IL2026
        // Reflection is partially used here and might not be trim-compatible
        // unless JsonSerializerIsReflectionEnabledByDefault is set to true in .csproj
        public async Task SetDarkModeAsync(bool darkMode)
        {
            try
            {
                string themeName = darkMode ? "Dark" : "Default";

                var mergedDictionaries = App.Current!.Resources.MergedDictionaries;

                // Create a copy for iteration and prevent modifying the original collection while iterating
                var mergedDictionariesCopy = new List<IResourceProvider>(mergedDictionaries);

                // Remove only the theme resource dictionaries, locale dictionaries are kept
                foreach (IResourceProvider dictionary in mergedDictionariesCopy)
                {
                    if (dictionary.TryGetResource("ThemeName", null, out object? value))
                    {
                        mergedDictionaries.Remove(dictionary);
                    }
                }

                Uri resourceUri = ResourceHelper.CreateResourceUriFromPath("/Themes/Theme_" + themeName + ".axaml");
                ResourceInclude themeResource = new(resourceUri) { Source = resourceUri };

                // Swapping the dictionary updates every control that binds to the theme brushes with DynamicResource
                mergedDictionaries.Add(themeResource);

                // Default keeps following the system theme like before, Dark forces the Fluent controls to dark
                App.Current.RequestedThemeVariant = darkMode ? ThemeVariant.Dark : ThemeVariant.Default;

                await _loggerService.LogInfoAsync($"Successfully changed theme to {themeName}");
            }
            catch (Exception ex)
            {
                await _loggerService.LogErrorAsync("An error has occured while changing theme", ex.Message);

                throw;
            }
        }
    }
}
