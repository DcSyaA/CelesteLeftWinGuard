namespace Celeste.Mod.CelesteLeftWinGuard;

[SettingName("MODOPTIONS_CELESTELEFTWINGUARD_TITLE")]
public class CelesteLeftWinGuardSettings : EverestModuleSettings
{
    [SettingName("MODOPTIONS_CELESTELEFTWINGUARD_ENABLED")]
    [SettingSubText("MODOPTIONS_CELESTELEFTWINGUARD_ENABLED_DESC")]
    public bool Enabled { get; set; } = true;

    [SettingName("MODOPTIONS_CELESTELEFTWINGUARD_BLOCKLEFTWIN")]
    [SettingSubText("MODOPTIONS_CELESTELEFTWINGUARD_BLOCKLEFTWIN_DESC")]
    public bool BlockLeftWin { get; set; } = true;

    [SettingName("MODOPTIONS_CELESTELEFTWINGUARD_BLOCKRIGHTWIN")]
    [SettingSubText("MODOPTIONS_CELESTELEFTWINGUARD_BLOCKRIGHTWIN_DESC")]
    public bool BlockRightWin { get; set; }

    [SettingName("MODOPTIONS_CELESTELEFTWINGUARD_ONLYWHENFOREGROUND")]
    [SettingSubText("MODOPTIONS_CELESTELEFTWINGUARD_ONLYWHENFOREGROUND_DESC")]
    public bool OnlyWhenCelesteIsForeground { get; set; } = true;
}
