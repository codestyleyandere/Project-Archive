-- Запуск из корня проекта через Lua 5.1. Игра и реальный профиль для этого теста не нужны.
local capturedText, shown, messages, combat, ready = "", 0, {}, false, true
local controls = {}
local function noop() end
-- Подменяем окно, чтобы проверить показ текста и закрытие без запуска клиента.
local function makeFrame(kind)
    local obj = { scripts = {} }
    function obj:SetScript(key, handler) self.scripts[key] = handler end
    function obj:Show() shown = shown + 1 end
    function obj:Hide() if self.scripts.OnHide then self.scripts.OnHide() end end
    function obj:SetText(text) if kind == "EditBox" then capturedText = text end end
    function obj:CreateTexture() return makeFrame("Texture") end
    function obj:CreateFontString() return makeFrame("FontString") end
    for _, m in ipairs({"SetFrameStrata","SetSize","SetPoint","EnableMouse","SetAllPoints","SetTexture",
                        "SetAutoFocus","SetFocus","ClearFocus","HighlightText"}) do obj[m] = noop end
    controls[kind] = obj
    return obj
end
CreateFrame = makeFrame
SlashCmdList = {}
UIParent = {}
-- Фиксированные ответы совпадают с примером, который умеет читать приложение.
function print(text) table.insert(messages, text) end
function time() return 1798378932 end
function UnitClass() return "Паладин", "PALADIN" end
function UnitHealth() return 820 end
function UnitHealthMax() return 1000 end
function UnitLevel() return 39 end
function UnitPower() return 65 end
function UnitPowerMax() return 100 end
function UnitPowerType() return 0, "MANA" end
function GetRealZoneText() return "Нефритовый лес" end
function GetSpecialization() return 1 end
function GetSpecializationInfo() return 70, "Воздаяние" end
function UnitName() if ready then return "Лира" end end
function GetBuildInfo() return "5.4.8", "18414" end
function InCombatLockdown() return combat end
function UnitAffectingCombat() return false end

-- Загрузка регистрирует команду. Снимок должен появиться только после её вызова.
dofile("Source/AddOns/ArduionoGamepad/ArduionoGamepad.lua")
assert(_VERSION == "Lua 5.1")
assert(SLASH_ARDUIONOGAMEPAD1 == "/agp" and not ArduionoGamepadSnapshot)
local capture = SlashCmdList.ARDUIONOGAMEPAD
capture()
local sample = assert(io.open("Source/Examples/character-snapshot.txt", "r"))
local expected = sample:read("*l"):gsub("AGP1%-DEMO", "AGP1")
sample:close()
assert(capturedText == expected and ArduionoGamepadSnapshot == expected and shown == 1)
controls.EditBox.scripts.OnEscapePressed()
-- В бою и до завершения загрузки сохраняется последний успешный результат.
combat = true
capture()
combat, ready = false, false
capture()
assert(shown == 1 and #messages == 2 and ArduionoGamepadSnapshot == expected)
ready = true
-- Проверяем пропущенную специализацию и символы, способные сдвинуть поля формата.
GetSpecialization = nil
function GetRealZoneText() return 'Город~"A"\\B|C\nD' end
capture()
assert(shown == 2 and capturedText:find("~—~39~Город  A  B C D~", 1, true))
assert(ArduionoGamepadSnapshot == capturedText)
io.write("Lua 5.1: OK\n")
