using KleeneStar.Core;
using KleeneStar.Core.WebAttribute;
using KleeneStar.Core.WebControl;
using KleeneStar.Core.WebDataImport;
using KleeneStar.Core.WebManager;
using KleeneStar.Core.WebParameter;
using KleeneStar.Core.WebScope;
using KleeneStar.Core.WebUri;
using KleeneStar.Mail.WebMail;
using KleeneStar.Mail.WebMail.Inbound;
using KleeneStar.Mail.WebParameter;
using KleeneStar.Model.Entities;
using System;
using System.Linq;
using WebExpress.WebApp.WebControl;
using WebExpress.WebApp.WebData;
using WebExpress.WebApp.WebPage;
using WebExpress.WebApp.WebScope;
using WebExpress.WebCore.Internationalization;
using WebExpress.WebCore.WebAttribute;
using WebExpress.WebCore.WebMessage;
using WebExpress.WebCore.WebPage;
using WebExpress.WebUI.WebControl;
using WebExpress.WebUI.WebIcon;
using WebExpress.WebIndex.Queries;

namespace KleeneStar.Mail.WWW.Intake._workspacekey_
{
    /// <summary>
    /// Writes a new mail intake; the page of an existing one shares the form.
    /// </summary>
    [WebIcon<IconPlus>]
    [Title("kleenestar.mail:inbox.title")]
    [Scope<IScopeGeneral>]
    [Scope<IScopeWorkspaceAdministration>]
    public sealed class Add : IPage<VisualTreeWebApp>, IScopeGeneral, IScopeWorkspaceAdministration
    {
        /// <summary>
        /// Initializes a new instance of the class.
        /// </summary>
        public Add()
        {
        }

        /// <summary>
        /// Processing of the resource.
        /// </summary>
        /// <param name="renderContext">The context for rendering the page.</param>
        /// <param name="visualTree">The visual tree of the web application.</param>
        public void Process(IRenderContext renderContext, VisualTreeWebApp visualTree)
        {
            Render(renderContext, visualTree, null);
        }

        /// <summary>
        /// Renders the form of an intake.
        /// </summary>
        /// <param name="renderContext">The context for rendering the page.</param>
        /// <param name="visualTree">The visual tree of the web application.</param>
        /// <param name="inboxId">The intake from the address, or <c>null</c> for a new one.</param>
        internal static void Render(IRenderContext renderContext, VisualTreeWebApp visualTree, string inboxId)
        {
            InboxAuthorization.Demand(renderContext?.Request);

            string Translate(string key) => I18N.Translate(renderContext, key);

            var keyParameter = renderContext.Request.GetParameter<WorkspaceKeyParameter>();
            var workspace = InboxAuthorization.WorkspaceOf(renderContext.Request);
            var inbox = Guid.TryParse(inboxId, out var id) ? MailHub.InboundMailManager.GetInbox(id) : null;

            visualTree.BreadcrumbUri = WorkspaceBreadcrumb.For(renderContext, workspace, CoreHub.GetUri<Index>()?.BindParameters(keyParameter), renderContext.Request.Uri);
            visualTree.Content.MainPanel.Headline.Title = "kleenestar.mail:inbox.title";

            var overview = CoreHub.GetUri<Index>()?.BindParameters(keyParameter);

            visualTree.Content.MainPanel.Headline.AddPrologue(new ControlButtonLink("mail-inbox-back")
            {
                Text = _ => "kleenestar.mail:inbox.back",
                Icon = _ => new IconArrowLeft(),
                Margin = _ => new PropertySpacingMargin(PropertySpacing.Space.Two),
                BackgroundColor = _ => new PropertyColorButton(TypeColorButton.Secondary),
                Outline = _ => true,
                Uri = _ => overview
            });

            if (workspace is null || (inboxId is not null && inbox?.WorkspaceId != workspace.Id))
            {
                return;
            }

            var name = new ControlFormItemInputText("mail-inbox-name")
            {
                Name = _ => "name",
                Label = _ => "kleenestar.mail:inbox.name",
                Required = _ => true
            };
            var folder = new ControlFormItemInputText("mail-inbox-folder")
            {
                Name = _ => "folder",
                Label = _ => "kleenestar.mail:inbox.folder",
                Help = _ => "kleenestar.mail:inbox.folder.help",
                Required = _ => true
            };
            var address = new ControlFormItemInputText("mail-inbox-address")
            {
                Name = _ => "address",
                Label = _ => "kleenestar.mail:inbox.address",
                Help = _ => "kleenestar.mail:inbox.address.help"
            };
            var @class = new ControlFormItemInputSelection("mail-inbox-class")
            {
                Name = _ => "classId",
                Label = _ => "kleenestar.mail:inbox.class",
                Required = _ => true,
                StickySelection = _ => true
            };

            var workspaceId = workspace.Id;

            foreach (var item in CoreHub.ClassManager.GetClasses(new Query<Class>().Where(x => x.WorkspaceId == workspaceId)).OrderBy(x => x.Name))
            {
                var label = item.Name;

                @class.Add(new ControlFormItemInputSelectionItem(item.Id.ToString()) { Text = _ => label, Icon = _ => new IconCube() });
            }

            var unknown = new ControlFormItemInputSelection("mail-inbox-unknown")
            {
                Name = _ => "unknown",
                Label = _ => "kleenestar.mail:inbox.unknown",
                Help = _ => "kleenestar.mail:inbox.unknown.help",
                Required = _ => true,
                StickySelection = _ => true
            };

            unknown.Add
            (
                new ControlFormItemInputSelectionItem("reject") { Text = _ => Translate("kleenestar.mail:inbox.unknown.reject"), Icon = _ => new IconXmark(), Color = _ => TypeColorSelection.Danger },
                new ControlFormItemInputSelectionItem("accept") { Text = _ => Translate("kleenestar.mail:inbox.unknown.accept"), Icon = _ => new IconCheck(), Color = _ => TypeColorSelection.Warning }
            );

            var state = new ControlFormItemInputSelection("mail-inbox-state")
            {
                Name = _ => "state",
                Label = _ => "kleenestar.mail:inbox.state",
                Required = _ => true,
                StickySelection = _ => true
            };

            state.Add
            (
                new ControlFormItemInputSelectionItem("active") { Text = _ => Translate("kleenestar.mail:inbox.state.active"), Icon = _ => ChoiceIcon.State("active"), Color = _ => TypeColorSelection.Success },
                new ControlFormItemInputSelectionItem("disabled") { Text = _ => Translate("kleenestar.mail:inbox.state.disabled"), Icon = _ => ChoiceIcon.State("disabled"), Color = _ => TypeColorSelection.Danger }
            );

            var form = new ControlDataForm("mail-inbox-form")
            {
                ServiceFactory = _ => DataServiceDescriptor.FormData(CoreHub.GetUri<Api._1_.Inboxes._workspacekey_.Index>()?.BindParameters(keyParameter)?.ToString()),
                ItemId = _ => inbox?.Id.ToString(),
                Mode = _ => (inbox is null ? TypeRestFormMode.Add : TypeRestFormMode.Edit).ToMode(),
                Method = _ => RequestMethod.POST,
                SuccessAction = _ => TypeRestFormSuccess.FollowUri
            };

            form.Add(new PresetHiddenInput("mail-inbox-id") { Name = _ => "id", Value = _ => inbox?.Id.ToString() ?? string.Empty });
            form.Add(name, folder, address, @class, unknown, state);
            form.AddPrimaryButton(new ControlFormItemButtonSubmit()
            {
                Text = _ => "kleenestar.mail:inbox.save",
                Icon = _ => new IconSave(),
                Color = _ => new PropertyColorButton(TypeColorButton.Primary)
            });

            if (inbox is null)
            {
                // the fields a mapping can fill depend on the class, so it follows the saved intake
                visualTree.Content.MainPanel.AddPrimary(form);

                return;
            }

            var tabs = new ControlTab("mail-inbox-tabs")
            {
                Layout = _ => TypeLayoutTab.Underline
            };

            tabs.Add(new ControlTabView("mail-inbox-settings")
            {
                Title = _ => "kleenestar.mail:inbox.settings",
                Icon = _ => new IconEnvelope()
            }.Add(form));
            tabs.Add(new ControlTabView("mail-inbox-mapping-view")
            {
                Title = _ => "kleenestar.mail:inbox.mapping",
                Icon = _ => new IconArrowRightToBracket()
            }.Add(Mapping(inbox, keyParameter, Translate)));
            visualTree.Content.MainPanel.AddPrimary(tabs);
        }

        /// <summary>
        /// The mapping of a saved intake: which attributes of a new object are filled from its
        /// mail.
        /// </summary>
        /// <param name="inbox">The intake.</param>
        /// <param name="keyParameter">The workspace of the address.</param>
        /// <param name="translate">Translates a key.</param>
        /// <returns>The description and the form.</returns>
        private static IControl[] Mapping(MailInbox inbox, WorkspaceKeyParameter keyParameter, Func<string, string> translate)
        {
            var description = new ControlText()
            {
                Text = _ => "kleenestar.mail:inbox.mapping.description",
                TextColor = _ => new PropertyColorText(TypeColorText.Secondary),
                Margin = _ => new PropertySpacingMargin(PropertySpacing.Space.None, PropertySpacing.Space.None, PropertySpacing.Space.Three, PropertySpacing.Space.None)
            };
            var input = new ControlFormItemInputBlocks("mail-inbox-mapping")
            {
                Name = _ => "mapping",
                Label = _ => "kleenestar.mail:inbox.mapping",
                Help = _ => "kleenestar.mail:inbox.mapping.help"
            };

            ImportBlocks.Configure
            (
                input,
                MailMapping.Targets(inbox.ClassId),
                [.. MailMapping.Columns.Select(x => (x, $"{x} - {translate("kleenestar.mail:inbox.mapping.column." + x)}"))],
                "kleenestar.mail:inbox.mapping.block"
            );

            var form = new ControlDataForm("mail-inbox-mapping-form")
            {
                ServiceFactory = _ => DataServiceDescriptor.FormData(CoreHub.GetUri<Api._1_.Inboxes._workspacekey_.Mapping>()?.BindParameters(keyParameter)?.ToString()),
                ItemId = _ => inbox.Id.ToString(),
                Mode = _ => TypeRestFormMode.Edit.ToMode(),
                Method = _ => RequestMethod.POST,
                SuccessAction = _ => TypeRestFormSuccess.FollowUri
            };

            form.Add(new PresetHiddenInput("mail-inbox-mapping-id") { Name = _ => "id", Value = _ => inbox.Id.ToString() });
            form.Add(input);
            form.AddPrimaryButton(new ControlFormItemButtonSubmit()
            {
                Text = _ => "kleenestar.mail:inbox.save",
                Icon = _ => new IconSave(),
                Color = _ => new PropertyColorButton(TypeColorButton.Primary)
            });

            return [description, form];
        }
    }
}
