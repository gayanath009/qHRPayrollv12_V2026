-- ============================================================================
-- HR Letters Module Database Schema, Seed Templates, Privileges & WF Config
-- Target Databases: qHRMasterV28 (SOFT-NB-095) and qHRMasterLive (DB03\SQL01)
-- ============================================================================

-- 1. HR_Letter_Template
IF NOT EXISTS (SELECT * FROM sys.objects WHERE object_id = OBJECT_ID(N'[dbo].[HR_Letter_Template]') AND type = 'U')
BEGIN
    CREATE TABLE [dbo].[HR_Letter_Template] (
        [Template_Id]     INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [Template_Code]   NVARCHAR(50)      NOT NULL UNIQUE,
        [Category]        NVARCHAR(50)      NOT NULL,
        [Template_Name]   NVARCHAR(200)     NOT NULL,
        [Default_Wf_Code] NVARCHAR(50)      NOT NULL,
        [Subject_Line]    NVARCHAR(300)     NULL,
        [Body_Content]    NVARCHAR(MAX)     NOT NULL,
        [Signatory_Title] NVARCHAR(150)     NOT NULL DEFAULT 'Human Resource Manager',
        [Docx_Blob]       VARBINARY(MAX)    NULL,
        [Is_Active]       BIT               NOT NULL DEFAULT 1,
        [Rec_Stat]        SMALLINT          NOT NULL DEFAULT 1,
        [Crt_By]          INT               NULL,
        [Crt_DateTime]    DATETIME          NOT NULL DEFAULT GETDATE(),
        [Mdf_By]          INT               NULL,
        [Mdf_DateTime]    DATETIME          NULL
    );
END
GO

-- 2. HR_Letter_Request
IF NOT EXISTS (SELECT * FROM sys.objects WHERE object_id = OBJECT_ID(N'[dbo].[HR_Letter_Request]') AND type = 'U')
BEGIN
    CREATE TABLE [dbo].[HR_Letter_Request] (
        [Request_Id]              INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [Ref_No]                  NVARCHAR(60)      NOT NULL,
        [Emp_Sys_Id]              INT               NOT NULL,
        [Template_Id]             INT               NOT NULL,
        [Letter_Category]         NVARCHAR(50)      NOT NULL,
        [Purpose]                 NVARCHAR(150)     NOT NULL,
        [Purpose_Other]           NVARCHAR(300)     NULL,
        [Addressee]               NVARCHAR(250)     NULL,
        [Bank_Name]               NVARCHAR(200)     NULL,
        [Bank_Address]            NVARCHAR(300)     NULL,
        [Account_Number]          NVARCHAR(100)     NULL,
        [Current_Salary]          DECIMAL(18,2)     NULL,
        [Loan_Amount]             DECIMAL(18,2)     NULL,
        [Current_Loan_Balance]    DECIMAL(18,2)     NULL,
        [Settlement_Info]         NVARCHAR(150)     NULL,
        [Visa_Country]            NVARCHAR(150)     NULL,
        [Visa_Type]               NVARCHAR(150)     NULL,
        [Signature_Flow]          NVARCHAR(50)      NULL,
        [Requires_Polo_Owwa]      BIT               NOT NULL DEFAULT 0,
        [Include_Salary]          BIT               NOT NULL DEFAULT 1,
        [Noc_Type]                NVARCHAR(100)     NULL,
        [Travel_From_Date]        DATE              NULL,
        [Travel_To_Date]          DATE              NULL,
        [Last_Working_Day]        DATE              NULL,
        [Additional_Notes]        NVARCHAR(MAX)     NULL,
        [Fields_Json]             NVARCHAR(MAX)     NULL,
        [Wf_Code]                 NVARCHAR(50)      NOT NULL,
        [Wf_Status]               NVARCHAR(50)      NOT NULL DEFAULT 'Pending',
        [Current_Step_No]         INT               NOT NULL DEFAULT 1,
        [Current_Step_Name]       NVARCHAR(100)     NULL,
        [Current_Approver_Emp_Id] INT               NULL,
        [Hr_Assistant_Emp_Id]     INT               NULL,
        [Is_Work_Task_Done]       BIT               NOT NULL DEFAULT 0,
        [Completed_DateTime]      DATETIME          NULL,
        [Rec_Stat]                SMALLINT          NOT NULL DEFAULT 1,
        [Crt_By]                  INT               NULL,
        [Crt_DateTime]            DATETIME          NOT NULL DEFAULT GETDATE(),
        [Mdf_By]                  INT               NULL,
        [Mdf_DateTime]            DATETIME          NULL,
        CONSTRAINT [FK_HRLetterReq_Template] FOREIGN KEY ([Template_Id]) REFERENCES [dbo].[HR_Letter_Template]([Template_Id])
    );

    CREATE INDEX [IX_HRLetterReq_EmpSysId] ON [dbo].[HR_Letter_Request]([Emp_Sys_Id]);
    CREATE INDEX [IX_HRLetterReq_Approver] ON [dbo].[HR_Letter_Request]([Current_Approver_Emp_Id], [Wf_Status]);
END
GO

-- 3. HR_Letter_Wf_History
IF NOT EXISTS (SELECT * FROM sys.objects WHERE object_id = OBJECT_ID(N'[dbo].[HR_Letter_Wf_History]') AND type = 'U')
BEGIN
    CREATE TABLE [dbo].[HR_Letter_Wf_History] (
        [History_Id]       INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [Request_Id]       INT               NOT NULL,
        [Step_No]          INT               NOT NULL,
        [Step_Name]        NVARCHAR(100)     NOT NULL,
        [Action_By_Emp_Id] INT               NOT NULL,
        [Action_By_Name]   NVARCHAR(150)     NULL,
        [Action_Status]    NVARCHAR(50)      NOT NULL,
        [Comments]         NVARCHAR(1000)    NULL,
        [Action_DateTime]  DATETIME          NOT NULL DEFAULT GETDATE(),
        CONSTRAINT [FK_HRLetterHist_Request] FOREIGN KEY ([Request_Id]) REFERENCES [dbo].[HR_Letter_Request]([Request_Id]) ON DELETE CASCADE
    );

    CREATE INDEX [IX_HRLetterHist_RequestId] ON [dbo].[HR_Letter_Wf_History]([Request_Id]);
END
GO

-- 4. Seed All 8 Letter Templates (from Salary Certficate Templates.docx + NOC & Experience Letter)
IF NOT EXISTS (SELECT 1 FROM [dbo].[HR_Letter_Template] WHERE [Template_Code] = 'SAL_BANK_LOAN')
BEGIN
    INSERT INTO [dbo].[HR_Letter_Template] ([Template_Code], [Category], [Template_Name], [Default_Wf_Code], [Subject_Line], [Body_Content], [Signatory_Title], [Is_Active], [Rec_Stat], [Crt_By])
    VALUES (
        'SAL_BANK_LOAN',
        'Salary Certificate',
        '1. Salary Certificate for Bank - Bank Loans',
        'HRL_SAL_LOAN',
        'SALARY CERTIFICATE',
        N'Our Ref.: {{ReferenceNumber}}
Date: {{Date}}

The Manager
{{BankName}}
{{BankAddress}}
Doha, Qatar.

Dear Sir/Madam,

This is to certify that {{CourtesyTitle}} {{FullName}}, holder of QID No. {{QIDNumber}}, is a confirmed employee of Qatar Computer Services, CR No. 6816. {{PronounSubject}} joined the company on {{DateOfJoining}} and is currently working as a {{Designation}}. {{PronounPossessive}} present monthly gross salary is Qr. {{SalaryAmount}}/- (Qatari Riyals {{SalaryInWords}} only) per month.

To assist {{CourtesyTitle}} {{FullName}} in applying for a {{FacilityName}}, we confirm that {{PronounPossessiveLower}} monthly salary will continue to be paid to {{PronounPossessiveLower}} account number {{BankAccountNumber}} with your bank.

If {{CourtesyTitle}} {{FullName}} resigns or {{PronounPossessiveLower}} employment is terminated by this Company, we will inform you accordingly and will pay all amount of End of Service Benefits due to {{PronounObject}}, if any, to {{PronounPossessiveLower}} aforementioned Bank account if in any case {{PronounSubjectLower}} has an outstanding debt to your bank.

We also confirm that both monthly salary and end of service benefits will not be transferred to another bank without obtaining a written Clearance Letter from your bank.

The above-named employee fully understands that Qatar Computer Services does not in any way hold itself responsible for any debts incurred by {{PronounObject}} and that granting a {{FacilityName}} is at the sole discretion of your bank.

Yours faithfully,

{{SignatoryName}}
{{SignatoryTitle}}',
        'Human Resource Manager',
        1, 1, 1
    );
END

IF NOT EXISTS (SELECT 1 FROM [dbo].[HR_Letter_Template] WHERE [Template_Code] = 'SAL_BANK_GEN')
BEGIN
    INSERT INTO [dbo].[HR_Letter_Template] ([Template_Code], [Category], [Template_Name], [Default_Wf_Code], [Subject_Line], [Body_Content], [Signatory_Title], [Is_Active], [Rec_Stat], [Crt_By])
    VALUES (
        'SAL_BANK_GEN',
        'Salary Certificate',
        '2. Salary Certificate for Bank - Generic',
        'HRL_STANDARD',
        'SALARY CERTIFICATE',
        N'Our Ref.: {{ReferenceNumber}}
Date: {{Date}}

The Manager
{{BankName}}
{{BankAddress}}

Dear Sir/Madam,

This is to certify that {{CourtesyTitle}} {{FullName}}, holder of QID No. {{QIDNumber}}, is a confirmed employee of Qatar Computer Services, CR No. 6816.

{{PronounSubject}} joined the company on {{DateOfJoining}} and is currently working as {{Designation}}. {{PronounPossessive}} present gross salary is QR {{SalaryAmount}}/- (Qatari Riyals {{SalaryInWords}} only) per month.

This certificate is issued upon the request of the employee for whatever legal purpose it may serve.

Yours faithfully,

{{SignatoryName}}
{{SignatoryTitle}}',
        'Human Resource Manager',
        1, 1, 1
    );
END

IF NOT EXISTS (SELECT 1 FROM [dbo].[HR_Letter_Template] WHERE [Template_Code] = 'EMP_TWIMC')
BEGIN
    INSERT INTO [dbo].[HR_Letter_Template] ([Template_Code], [Category], [Template_Name], [Default_Wf_Code], [Subject_Line], [Body_Content], [Signatory_Title], [Is_Active], [Rec_Stat], [Crt_By])
    VALUES (
        'EMP_TWIMC',
        'Employment Certificate',
        '3. Employment Certificate (To Whom It May Concern)',
        'HRL_STANDARD',
        'TO WHOM IT MAY CONCERN',
        N'Our Ref.: {{ReferenceNumber}}
Date: {{Date}}

TO WHOM IT MAY CONCERN

This is to certify that {{CourtesyTitle}} {{FullName}}, holder of QID No. {{QIDNumber}}, is a confirmed employee of {{CompanyName}}, CR No. {{CRNumber}}.

{{PronounSubject}} joined the company on {{DateOfJoining}} and is currently working as {{Designation}}. {{PronounPossessive}} present monthly gross salary is QR {{SalaryAmount}}/- (Qatari Riyals {{SalaryInWords}} only) per month.

This certification is issued to {{CourtesyTitle}} {{FullName}} upon {{PronounPossessiveLower}} request for whatever legal purpose it may serve.

Issued on this {{Day}} of {{Month}} {{Year}} at {{CompanyName}}, Doha, Qatar.

Yours faithfully,

{{SignatoryName}}
{{SignatoryTitle}}',
        'Human Resource Manager',
        1, 1, 1
    );
END

IF NOT EXISTS (SELECT 1 FROM [dbo].[HR_Letter_Template] WHERE [Template_Code] = 'EMP_VISA')
BEGIN
    INSERT INTO [dbo].[HR_Letter_Template] ([Template_Code], [Category], [Template_Name], [Default_Wf_Code], [Subject_Line], [Body_Content], [Signatory_Title], [Is_Active], [Rec_Stat], [Crt_By])
    VALUES (
        'EMP_VISA',
        'Employment Certificate',
        '4. Employment Certificate (Visa Purposes)',
        'HRL_STANDARD',
        'EMPLOYMENT CERTIFICATE - VISA PURPOSE',
        N'Our Ref.: {{ReferenceNumber}}
Date: {{Date}}

The Consular
Visa Section
{{Addressee}}
Embassy of {{VisaCountry}}
Doha, Qatar

Dear Sir/Madam,

This letter is to confirm that {{CourtesyTitle}} {{FullName}}, holder of {{Nationality}} Passport No. {{PassportNumber}} and Qatar ID No. {{QIDNumber}}, has been employed with {{CompanyName}}, CR No. {{CRNumber}}, as {{Designation}} since {{DateOfJoining}}.

{{PronounSubject}} is currently drawing a monthly salary of QR {{SalaryAmount}}/- (Qatari Riyals {{SalaryInWords}} only).

This letter is issued upon {{PronounPossessiveLower}} request for the purpose of applying for a {{VisaType}} through the Embassy of {{VisaCountry}}.

Thanking you in anticipation.

Yours faithfully,

{{SignatoryName}}
{{SignatoryTitle}}',
        'Human Resource Manager',
        1, 1, 1
    );
END

IF NOT EXISTS (SELECT 1 FROM [dbo].[HR_Letter_Template] WHERE [Template_Code] = 'EMP_GEN')
BEGIN
    INSERT INTO [dbo].[HR_Letter_Template] ([Template_Code], [Category], [Template_Name], [Default_Wf_Code], [Subject_Line], [Body_Content], [Signatory_Title], [Is_Active], [Rec_Stat], [Crt_By])
    VALUES (
        'EMP_GEN',
        'Employment Certificate',
        '5. Employment Certificate (Generic)',
        'HRL_STANDARD',
        'EMPLOYMENT CERTIFICATE',
        N'Our Ref.: {{ReferenceNumber}}
Date: {{Date}}

{{Addressee}}

Dear Sir/Madam,

This is to certify that {{CourtesyTitle}} {{FullName}}, a {{Nationality}} national, holding Passport No. {{PassportNumber}} and Qatar ID No. {{QIDNumber}}, is a confirmed employee of {{CompanyName}} since {{DateOfJoining}}.

{{PronounSubject}} is currently working as {{Designation}} and drawing a monthly salary of QR {{SalaryAmount}}/- (Qatari Riyals {{SalaryInWords}} only) per month.

This certificate is issued upon {{PronounPossessiveLower}} request to be submitted for the purpose of {{PurposeDetail}}.

Issued on this {{Day}} of {{Month}} {{Year}} at {{CompanyName}}, Doha, Qatar.

Yours faithfully,

{{SignatoryName}}
{{SignatoryTitle}}',
        'Human Resource Manager',
        1, 1, 1
    );
END

IF NOT EXISTS (SELECT 1 FROM [dbo].[HR_Letter_Template] WHERE [Template_Code] = 'EMP_POLO_OWWA')
BEGIN
    INSERT INTO [dbo].[HR_Letter_Template] ([Template_Code], [Category], [Template_Name], [Default_Wf_Code], [Subject_Line], [Body_Content], [Signatory_Title], [Is_Active], [Rec_Stat], [Crt_By])
    VALUES (
        'EMP_POLO_OWWA',
        'Employment Certificate',
        '6. Employment Certificate - POLO-OWWA Document (Filipino Nationals)',
        'HRL_STANDARD',
        'Certificate of Employment',
        N'Our Ref.: {{ReferenceNumber}}
Date: {{Date}}

POLO-OWWA
Doha-Qatar

Dear Sir/Madam,

Subject: Certificate of Employment

This is to certify that {{CourtesyTitle}} {{FullName}}, a {{Nationality}} national, holder of Passport No. {{PassportNumber}} and Qatar Resident Permit No. / QID No. {{QIDNumber}}, is a bona fide employee of Qatar Computer Services W.L.L., CR No. 6816, since {{DateOfJoining}}.

{{PronounSubject}} is currently working in the capacity of {{Designation}}.

This certification is issued to {{CourtesyTitle}} {{FullName}} upon {{PronounPossessiveLower}} request for whatever legal purpose it may serve.

Yours faithfully,

{{SignatoryName}}
{{SignatoryTitle}}',
        'Human Resource Manager',
        1, 1, 1
    );
END

IF NOT EXISTS (SELECT 1 FROM [dbo].[HR_Letter_Template] WHERE [Template_Code] = 'NOC_GEN')
BEGIN
    INSERT INTO [dbo].[HR_Letter_Template] ([Template_Code], [Category], [Template_Name], [Default_Wf_Code], [Subject_Line], [Body_Content], [Signatory_Title], [Is_Active], [Rec_Stat], [Crt_By])
    VALUES (
        'NOC_GEN',
        'No Objection Certificate',
        '7. No Objection Certificate (NOC)',
        'HRL_STANDARD',
        'NO OBJECTION CERTIFICATE',
        N'Our Ref.: {{ReferenceNumber}}
Date: {{Date}}

{{Addressee}}

Dear Sir/Madam,

Subject: No Objection Certificate

This is to certify that {{CourtesyTitle}} {{FullName}}, a {{Nationality}} national, holding Passport No. {{PassportNumber}} and Qatar ID No. {{QIDNumber}}, is a full-time employee of {{CompanyName}}, CR No. {{CRNumber}}, working as {{Designation}} in the {{Department}} department since {{DateOfJoining}}.

Qatar Computer Services W.L.L. has NO OBJECTION to {{CourtesyTitle}} {{FullName}} for the purpose of {{NocType}} ({{PurposeDetail}}). {{TravelPeriodText}}

This No Objection Certificate is issued upon the employee''s request without any financial or legal liability on the part of the Company.

Yours faithfully,

{{SignatoryName}}
{{SignatoryTitle}}',
        'Human Resource Manager',
        1, 1, 1
    );
END

IF NOT EXISTS (SELECT 1 FROM [dbo].[HR_Letter_Template] WHERE [Template_Code] = 'EXP_LTR')
BEGIN
    INSERT INTO [dbo].[HR_Letter_Template] ([Template_Code], [Category], [Template_Name], [Default_Wf_Code], [Subject_Line], [Body_Content], [Signatory_Title], [Is_Active], [Rec_Stat], [Crt_By])
    VALUES (
        'EXP_LTR',
        'Experience Letter',
        '8. Experience Letter',
        'HRL_STANDARD',
        'EXPERIENCE CERTIFICATE',
        N'Our Ref.: {{ReferenceNumber}}
Date: {{Date}}

TO WHOM IT MAY CONCERN

Subject: Experience Certificate

This is to certify that {{CourtesyTitle}} {{FullName}}, holder of QID No. {{QIDNumber}} and Passport No. {{PassportNumber}}, has been employed with {{CompanyName}}, CR No. {{CRNumber}}, from {{DateOfJoining}} to {{LastWorkingDay}}.

During {{PronounPossessiveLower}} tenure with the Company, {{PronounSubjectLower}} served in the capacity of {{Designation}} in the {{Department}} department.

Throughout {{PronounPossessiveLower}} employment, {{CourtesyTitle}} {{FullName}} demonstrated professionalism, dedication, and strong technical competence in fulfilling {{PronounPossessiveLower}} duties and responsibilities.

We wish {{CourtesyTitle}} {{FullName}} every success in {{PronounPossessiveLower}} future endeavors.

Yours faithfully,

{{SignatoryName}}
{{SignatoryTitle}}',
        'Human Resource Manager',
        1, 1, 1
    );
END
GO

-- 5. Seed Separate Workflow Configurations in HrLvWfConfig (without disturbing existing workflows)
IF NOT EXISTS (SELECT 1 FROM [dbo].[HrLvWfConfig] WHERE [WfCode] = 'HRL_SAL_LOAN' AND [Rec_Stat] = 1)
BEGIN
    INSERT INTO [dbo].[HrLvWfConfig] ([LvTyp_Id], [WfCode], [Is_Enabled], [Approver_Config], [Policy_Rules], [Rec_Stat], [Crt_Id], [Crt_DateTime], [Wf_Type])
    VALUES (
        NULL,
        'HRL_SAL_LOAN',
        1,
        '{"HrManagerEmpId":6,"ReportingManagerEmpId":null,"FinanceEmpId":452,"CeoEmpId":11,"HrAssistantEmpId":259,"Steps":["HR Manager","Reporting Manager","Head of Finance","CEO","HR Assistant Task"]}',
        '{"LetterFlow":"SalaryCertificateBankLoan"}',
        1, 1, GETDATE(), 'HR Letters - Salary Certificate (Bank Loan)'
    );
END

IF NOT EXISTS (SELECT 1 FROM [dbo].[HrLvWfConfig] WHERE [WfCode] = 'HRL_STANDARD' AND [Rec_Stat] = 1)
BEGIN
    INSERT INTO [dbo].[HrLvWfConfig] ([LvTyp_Id], [WfCode], [Is_Enabled], [Approver_Config], [Policy_Rules], [Rec_Stat], [Crt_Id], [Crt_DateTime], [Wf_Type])
    VALUES (
        NULL,
        'HRL_STANDARD',
        1,
        '{"ReportingManagerEmpId":null,"HrManagerEmpId":6,"HrAssistantEmpId":259,"Steps":["Reporting Manager","HR Manager","HR Assistant Task"]}',
        '{"LetterFlow":"StandardHRLetter"}',
        1, 1, GETDATE(), 'HR Letters - Standard (HR Signature)'
    );
END

IF NOT EXISTS (SELECT 1 FROM [dbo].[HrLvWfConfig] WHERE [WfCode] = 'HRL_VISA_AUTH' AND [Rec_Stat] = 1)
BEGIN
    INSERT INTO [dbo].[HrLvWfConfig] ([LvTyp_Id], [WfCode], [Is_Enabled], [Approver_Config], [Policy_Rules], [Rec_Stat], [Crt_Id], [Crt_DateTime], [Wf_Type])
    VALUES (
        NULL,
        'HRL_VISA_AUTH',
        1,
        '{"ReportingManagerEmpId":null,"HrManagerEmpId":6,"CeoEmpId":11,"HrAssistantEmpId":259,"Steps":["Reporting Manager","HR Manager","CEO","HR Assistant Task"]}',
        '{"LetterFlow":"VisaAuthorizedSignatory"}',
        1, 1, GETDATE(), 'HR Letters - Visa (Authorized Signatory)'
    );
END
GO

-- 6. Seed Separate Privileges in SYS_SystemPrivilege and ADM_UserGroupPrivilege
DECLARE @ParentPrvId INT;
SELECT @ParentPrvId = Prv_Id FROM [dbo].[SYS_SystemPrivilege] WHERE Prv_Code = 'HRL';
IF @ParentPrvId IS NULL
BEGIN
    SELECT @ParentPrvId = ISNULL(MAX(Prv_Id), 0) + 1 FROM [dbo].[SYS_SystemPrivilege];
    INSERT INTO [dbo].[SYS_SystemPrivilege] ([Prv_Id], [Prv_Code], [Name_Eng], [Name_Arb], [Controller], [Action], [Parent_Id], [Rec_Stat], [Crt_DateTime], [Area])
    VALUES (@ParentPrvId, 'HRL', 'HR Letters', 'HR Letters', '', '', NULL, 1, GETDATE(), 'HRLetters');
END

DECLARE @PrvReqId INT, @PrvAppId INT, @PrvTplId INT;

SELECT @PrvReqId = Prv_Id FROM [dbo].[SYS_SystemPrivilege] WHERE Prv_Code = 'HRL_REQ';
IF @PrvReqId IS NULL
BEGIN
    SELECT @PrvReqId = ISNULL(MAX(Prv_Id), 0) + 1 FROM [dbo].[SYS_SystemPrivilege];
    INSERT INTO [dbo].[SYS_SystemPrivilege] ([Prv_Id], [Prv_Code], [Name_Eng], [Name_Arb], [Controller], [Action], [Parent_Id], [Rec_Stat], [Crt_DateTime], [Area])
    VALUES (@PrvReqId, 'HRL_REQ', 'HR Letter Requests', 'HR Letter Requests', 'HRLetter', 'Index', @ParentPrvId, 1, GETDATE(), 'HRLetters');
END

SELECT @PrvAppId = Prv_Id FROM [dbo].[SYS_SystemPrivilege] WHERE Prv_Code = 'HRL_APP';
IF @PrvAppId IS NULL
BEGIN
    SELECT @PrvAppId = ISNULL(MAX(Prv_Id), 0) + 1 FROM [dbo].[SYS_SystemPrivilege];
    INSERT INTO [dbo].[SYS_SystemPrivilege] ([Prv_Id], [Prv_Code], [Name_Eng], [Name_Arb], [Controller], [Action], [Parent_Id], [Rec_Stat], [Crt_DateTime], [Area])
    VALUES (@PrvAppId, 'HRL_APP', 'HR Letter Approvals', 'HR Letter Approvals', 'HRLetter', 'Pending', @ParentPrvId, 1, GETDATE(), 'HRLetters');
END

SELECT @PrvTplId = Prv_Id FROM [dbo].[SYS_SystemPrivilege] WHERE Prv_Code = 'HRL_TPL';
IF @PrvTplId IS NULL
BEGIN
    SELECT @PrvTplId = ISNULL(MAX(Prv_Id), 0) + 1 FROM [dbo].[SYS_SystemPrivilege];
    INSERT INTO [dbo].[SYS_SystemPrivilege] ([Prv_Id], [Prv_Code], [Name_Eng], [Name_Arb], [Controller], [Action], [Parent_Id], [Rec_Stat], [Crt_DateTime], [Area])
    VALUES (@PrvTplId, 'HRL_TPL', 'HR Letter Templates', 'HR Letter Templates', 'HRLetterTemplate', 'Index', @ParentPrvId, 1, GETDATE(), 'HRLetters');
END

-- Grant HRL_REQ to all active user groups so employees can request letters
INSERT INTO [dbo].[ADM_UserGroupPrivilege] ([Grp_Id], [Prv_Id], [Rec_View], [Rec_Add], [Rec_Edit], [Rec_Delete], [Rec_Stat], [Crt_DateTime])
SELECT g.Grp_Id, @PrvReqId, 1, 1, 1, 1, 1, GETDATE()
FROM [dbo].[ADM_UserGroup] g
WHERE g.Rec_Stat = 1
  AND NOT EXISTS (SELECT 1 FROM [dbo].[ADM_UserGroupPrivilege] p WHERE p.Grp_Id = g.Grp_Id AND p.Prv_Id = @PrvReqId AND p.Rec_Stat = 1);

-- Grant HRL_APP to Admin, HR Admin, HR Assistant, HR User, Top Management, OutSource Admin, BU Heads, Head of Finance
INSERT INTO [dbo].[ADM_UserGroupPrivilege] ([Grp_Id], [Prv_Id], [Rec_View], [Rec_Add], [Rec_Edit], [Rec_Delete], [Rec_Stat], [Crt_DateTime])
SELECT g.Grp_Id, @PrvAppId, 1, 1, 1, 0, 1, GETDATE()
FROM [dbo].[ADM_UserGroup] g
WHERE g.Grp_Id IN (1, 2, 3, 6, 7, 8, 9, 11, 13, 14)
  AND NOT EXISTS (SELECT 1 FROM [dbo].[ADM_UserGroupPrivilege] p WHERE p.Grp_Id = g.Grp_Id AND p.Prv_Id = @PrvAppId AND p.Rec_Stat = 1);

-- Grant HRL_TPL to Admin, HR Admin, HR Assistant, Sys Admin
INSERT INTO [dbo].[ADM_UserGroupPrivilege] ([Grp_Id], [Prv_Id], [Rec_View], [Rec_Add], [Rec_Edit], [Rec_Delete], [Rec_Stat], [Crt_DateTime])
SELECT g.Grp_Id, @PrvTplId, 1, 1, 1, 1, 1, GETDATE()
FROM [dbo].[ADM_UserGroup] g
WHERE g.Grp_Id IN (1, 2, 3, 9)
  AND NOT EXISTS (SELECT 1 FROM [dbo].[ADM_UserGroupPrivilege] p WHERE p.Grp_Id = g.Grp_Id AND p.Prv_Id = @PrvTplId AND p.Rec_Stat = 1);
GO
