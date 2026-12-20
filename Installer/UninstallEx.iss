// 自定义卸载向导（支持静默卸载、高 DPI 与深色主题、精确进程检测）
var
  ShouldDeleteAppData: Boolean;

function IsAppProcessRunning(): Boolean;
var
  ResultCode, I: Integer;
  Output: TExecOutput;
  Prefix: String;
begin
  Result := False;
  Prefix := '"' + Lowercase('{#MyAppExeName}') + '",';
  if ExecAndCaptureOutput(
    ExpandConstant('{sys}\tasklist.exe'),
    '/NH /FO CSV /FI "IMAGENAME eq {#MyAppExeName}"',
    '',
    SW_HIDE,
    ewWaitUntilTerminated,
    ResultCode,
    Output) and (ResultCode = 0) then
  begin
    for I := 0 to GetArrayLength(Output.StdOut) - 1 do
    begin
      if Pos(Prefix, Lowercase(Trim(Output.StdOut[I]))) = 1 then
      begin
        Result := True;
        Exit;
      end;
    end;
  end;
end;

function PromptUninstallOptions(): Boolean;
var
  CustomForm: TSetupForm;
  ProcessRunning: Boolean;
  ResultCode, BtnWidth, MarginX, Gap, BtnY: Integer;
  InfoLabel: TNewStaticText;
  KeepDataCheck: TNewCheckBox;
  BtnUninstall, BtnCancel: TNewButton;
begin
  Result := False;
  ShouldDeleteAppData := False;
  ProcessRunning := IsAppProcessRunning();

  // Inno Setup 6.6+ CreateCustomForm 内部自动按 DPI 缩放窗口宽高，传 100% 基准整数
  CustomForm := CreateCustomForm(460, 210, False, True);
  try
    CustomForm.Caption := ExpandConstant('{cm:UninstallWizardTitle}');
    CustomForm.Position := poScreenCenter;

    MarginX := ScaleX(22);

    InfoLabel := TNewStaticText.Create(CustomForm);
    InfoLabel.Parent := CustomForm;
    InfoLabel.Left := MarginX;
    InfoLabel.Top := ScaleY(20);
    InfoLabel.AutoSize := False;
    InfoLabel.Width := CustomForm.ClientWidth - MarginX * 2;
    InfoLabel.Height := ScaleY(86);
    InfoLabel.WordWrap := True;
    if ProcessRunning then
      InfoLabel.Caption := ExpandConstant('{cm:UninstallProcessRunning}')
    else
      InfoLabel.Caption := ExpandConstant('{cm:UninstallPreparing}');

    KeepDataCheck := TNewCheckBox.Create(CustomForm);
    KeepDataCheck.Parent := CustomForm;
    KeepDataCheck.Left := MarginX;
    KeepDataCheck.Top := ScaleY(118);
    KeepDataCheck.Width := CustomForm.ClientWidth - MarginX * 2;
    KeepDataCheck.Height := ScaleY(24);
    KeepDataCheck.Caption := ExpandConstant('{cm:KeepUserData}');
    KeepDataCheck.Checked := True;

    BtnUninstall := TNewButton.Create(CustomForm);
    BtnUninstall.Parent := CustomForm;
    BtnUninstall.Caption := ExpandConstant('{cm:ContinueUninstall}');
    BtnUninstall.ModalResult := mrOk;
    BtnUninstall.Default := True;

    BtnCancel := TNewButton.Create(CustomForm);
    BtnCancel.Parent := CustomForm;
    BtnCancel.Caption := ExpandConstant('{cm:UninstallCancel}');
    BtnCancel.ModalResult := mrCancel;
    BtnCancel.Cancel := True;

    BtnWidth := CustomForm.CalculateButtonWidth([BtnUninstall.Caption, BtnCancel.Caption]);
    if BtnWidth < ScaleX(88) then
      BtnWidth := ScaleX(88);

    Gap := ScaleX(10);
    BtnY := CustomForm.ClientHeight - ScaleY(46);

    BtnCancel.Width := BtnWidth;
    BtnCancel.Height := ScaleY(28);
    BtnCancel.Top := BtnY;
    BtnCancel.Left := CustomForm.ClientWidth - MarginX - BtnWidth;

    BtnUninstall.Width := BtnWidth;
    BtnUninstall.Height := ScaleY(28);
    BtnUninstall.Top := BtnY;
    BtnUninstall.Left := BtnCancel.Left - Gap - BtnWidth;

    if CustomForm.ShowModal() = mrOk then
    begin
      if ProcessRunning then
      begin
        Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM {#MyAppExeName} /T', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
        Sleep(400);
      end;
      ShouldDeleteAppData := not KeepDataCheck.Checked;
      Result := True;
    end;
  finally
    CustomForm.Free;
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  ResultCode: Integer;
begin
  if CurUninstallStep = usUninstall then
  begin
    if UninstallSilent then
    begin
      ShouldDeleteAppData := False;
      if IsAppProcessRunning() then
      begin
        Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM {#MyAppExeName} /T', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
        Sleep(400);
      end;
    end
    else if not PromptUninstallOptions() then
    begin
      Abort;
    end;
  end
  else if CurUninstallStep = usPostUninstall then
  begin
    if ShouldDeleteAppData then
    begin
      DelTree(ExpandConstant('{#MyAppDataDir}'), True, True, True);
    end;
  end;
end;
