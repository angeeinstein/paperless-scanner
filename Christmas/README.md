# Christmas theme

Decoration for the start screen: snowfall, trees with lights, a snowman, Santa's sleigh, presents, and snowballs. Moving the window whirls the snow, and an imported document sets off small fireworks. It shows from 1 December to 6 January while **Christmas theme** is enabled in Settings. It never covers the page review.

- `ChristmasTheme.cs` holds the setting and the season.
- `ChristmasWorld.cs` simulates snow, snowballs, the snowman and the sleigh. It does not use WPF.
- `ChristmasArt.cs` and `ChristmasScene.cs` draw the scene and handle the mouse.

If the scene fails, it hides itself and the app continues without it.

To remove the theme, delete this folder, the elements and lines containing `Christmas` in `MainWindow` and `SettingsWindow`, and the `Christmas…` texts in `Localization`.
