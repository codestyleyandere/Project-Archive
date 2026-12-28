-- Снимок создаётся один раз по команде игрока. Аддон не следит за боем.
-- Строку можно скопировать сразу. Файл SavedVariables пишет сам клиент позднее.
local panel, entry

-- Для повторного снимка используем то же окно и выделяем новую строку для копирования.
local function showSnapshot(text)
    if not panel then
        panel = CreateFrame("Frame", nil, UIParent)
        panel:SetFrameStrata("DIALOG")
        panel:SetSize(512, 128)
        panel:SetPoint("CENTER")
        panel:EnableMouse(true)
        local background = panel:CreateTexture(nil, "BACKGROUND")
        background:SetAllPoints()
        background:SetTexture(0.06, 0.10, 0.16, 0.98)

        local title = panel:CreateFontString(nil, "OVERLAY", "GameFontNormalLarge")
        title:SetPoint("TOPLEFT", 20, -16)
        title:SetText("Снимок персонажа")
        local hint = panel:CreateFontString(nil, "OVERLAY", "GameFontHighlight")
        hint:SetPoint("BOTTOMLEFT", 20, 16)
        hint:SetText("Ctrl+C  ·  Вставьте строку в «Клиент → Персонаж». Esc закроет окно.")

        local close = CreateFrame("Button", nil, panel, "UIPanelCloseButton")
        close:SetPoint("TOPRIGHT", -4, -4)
        close:SetScript("OnClick", function() panel:Hide() end)
        entry = CreateFrame("EditBox", nil, panel, "InputBoxTemplate")
        entry:SetSize(460, 32)
        entry:SetPoint("CENTER")
        entry:SetAutoFocus(false)
        entry:SetScript("OnEscapePressed", function() panel:Hide() end)
        entry:SetScript("OnEnterPressed", function() panel:Hide() end)
        panel:SetScript("OnHide", function() entry:ClearFocus() end)
    end
    panel:Show()
    entry:SetText(text)
    entry:SetFocus()
    entry:HighlightText()
end

-- Разделитель и кавычки заменяем пробелом, чтобы и файл, и буфер содержали одну простую строку.
local function field(text)
    text = tostring(text or ""):gsub('[%c~"\\|]', ' '):gsub('^%s+', ''):gsub('%s+$', '')
    if text == "" then return "—" end
    return text
end

-- Изменения состава полей согласуются с CharacterSnapshot.Parse и номером формата AGP1.
local function capture()
    -- При отказе оставляем последний успешный снимок без изменений.
    if InCombatLockdown() or UnitAffectingCombat("player") then
        print("Снимок доступен вне боя.")
        return
    end

    local name = UnitName("player")
    local class = UnitClass("player")
    local version, build = GetBuildInfo()
    local maxHealth = UnitHealthMax("player")
    local level = UnitLevel("player")
    if not name or not class or not version or not build or not maxHealth or maxHealth < 1 or not level or level < 1 then
        print("Данные персонажа пока недоступны. Повторите /agp после загрузки.")
        return
    end

    -- Отсутствие сведений о специализации допустимо, место поля в строке сохраняем.
    local spec = "—"
    local index = GetSpecialization and GetSpecialization()
    if index and GetSpecializationInfo then
        local _, label = GetSpecializationInfo(index)
        spec = label or spec
    end
    local _, power = UnitPowerType("player")
    local text = table.concat({
        "AGP1", time(), field(version) .. "." .. field(build), field(name), field(class), field(spec),
        level, field(GetRealZoneText()), UnitHealth("player"), maxHealth, field(power),
        UnitPower("player"), UnitPowerMax("player")
    }, "~")

    ArduionoGamepadSnapshot = text
    showSnapshot(text)
end

-- Регистрируем ручную команду. Загрузка дополнения сама по себе снимок не создаёт.
SLASH_ARDUIONOGAMEPAD1 = "/agp"
SlashCmdList.ARDUIONOGAMEPAD = capture
