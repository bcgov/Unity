using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.CookiePolicy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Logging;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using StackExchange.Profiling;
using StackExchange.Profiling.Storage;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Unity.AspNetCore.Mvc.UI.Theme.UX2;
using Unity.AspNetCore.Mvc.UI.Theme.UX2.Bundling;
using Unity.Flex.Web;
using Unity.GrantManager.ApplicationForms;
using Unity.GrantManager.Controllers.Auth.FormSubmission;
using Unity.GrantManager.Controllers.Authentication.FormSubmission;
using Unity.GrantManager.Controllers.Authentication.FormSubmission.FormIdResolvers;
using Unity.GrantManager.EntityFrameworkCore;
using Unity.GrantManager.HealthChecks;
using Unity.GrantManager.Localization;
using Unity.GrantManager.MultiTenancy;
using Unity.GrantManager.Web.Components.MiniProfiler;
using Unity.GrantManager.Web.Exceptions;
using Unity.GrantManager.Web.Filters;
using Unity.GrantManager.Web.Identity;
using Unity.GrantManager.Web.Middleware;
using Unity.GrantManager.Web.Identity.Policy;
using Unity.GrantManager.Web.Menus;
using Unity.GrantManager.Web.Settings;
using Unity.Identity.Web;
using Unity.Notifications.Web;
using Unity.Payments;
using Unity.Payments.Web;
using Unity.TenantManagement.Web;
using Volo.Abp;
using Volo.Abp.AspNetCore.Auditing;
using Volo.Abp.AspNetCore.ExceptionHandling;
using Volo.Abp.AspNetCore.Authentication.OpenIdConnect;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.AspNetCore.Mvc.AntiForgery;
using Volo.Abp.AspNetCore.Mvc.Localization;
using Volo.Abp.AspNetCore.Mvc.UI.Bundling;
using Volo.Abp.AspNetCore.Mvc.UI.Theme.Shared;
using Volo.Abp.AspNetCore.Serilog;
using Volo.Abp.Auditing;
using Volo.Abp.Autofac;
using Volo.Abp.BlobStoring;
using Volo.Abp.Identity;
using Volo.Abp.Localization;
using Volo.Abp.Modularity;
using Volo.Abp.OpenIddict.Tokens;
using Volo.Abp.SecurityLog;
using Volo.Abp.Security.Claims;
using Volo.Abp.SettingManagement.Web;
using Volo.Abp.SettingManagement.Web.Pages.SettingManagement;
using Volo.Abp.Swashbuckle;
using Volo.Abp.Timing;
using Volo.Abp.Ui.LayoutHooks;
using Volo.Abp.UI.Navigation;
using Volo.Abp.UI.Navigation.Urls;
using Volo.Abp.Users;
using Volo.Abp.VirtualFileSystem;
using StackExchange.Redis;
using Microsoft.AspNetCore.DataProtection;
using Unity.Modules.Shared.Utils;
using Unity.Notifications.Web.Bundling;
using Unity.Reporting.Web;
using Unity.AI.Web;
using Unity.GrantManager.Web.Views.Settings;
using Prometheus;

namespace Unity.GrantManager.Web;

[DependsOn(
    typeof(AbpAutofacModule),
    typeof(GrantManagerHttpApiModule),
    typeof(GrantManagerApplicationModule),
    typeof(GrantManagerEntityFrameworkCoreModule),
    typeof(AbpLocalizationModule),
    typeof(AbpIdentityDomainModule),
    typeof(AbpAutofacModule),
    typeof(AbpSettingManagementWebModule),
    typeof(UnityAspNetCoreMvcUIThemeUX2Module),
    typeof(UnityTenantManagementWebModule),
    typeof(AbpAspNetCoreSerilogModule),
    typeof(AbpSwashbuckleModule),
    typeof(AbpAspNetCoreAuthenticationOpenIdConnectModule),
    typeof(UnitydentityWebModule),
    typeof(AbpBlobStoringModule),
    typeof(PaymentsWebModule),
    typeof(AbpBlobStoringModule),
    typeof(NotificationsWebModule),
    typeof(FlexWebModule),
    typeof(ReportingWebModule),
    typeof(AIWebModule)
)]

public class GrantManagerWebModule : AbpModule
{
    public override void PreConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.PreConfigure<AbpMvcDataAnnotationsLocalizationOptions>(options =>
        {
            options.AddAssemblyResource(
                typeof(GrantManagerResource),
                typeof(GrantManagerDomainModule).Assembly,
                typeof(GrantManagerDomainSharedModule).Assembly,
                typeof(GrantManagerApplicationModule).Assembly,
                typeof(GrantManagerApplicationContractsModule).Assembly,
                typeof(GrantManagerWebModule).Assembly
            );
        });

        Configure<TokenCleanupOptions>(options =>
        {
            options.IsCleanupEnabled = false; // not used
        });
    }

    private static readonly string[] _liveHealthCheckTags = ["live"];
    private static readonly string[] _readyHealthCheckTags = ["ready"];
    private static readonly string[] _startupHealthCheckTags = ["startup"];

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        var hostingEnvironment = context.Services.GetHostingEnvironment();
        var configuration = context.Services.GetConfiguration();

        // Pre-warm the EF Core query pipeline after startup (web host only, not DbMigrator)
        context.Services.Configure<DbWarmupOptions>(configuration.GetSection(DbWarmupOptions.SectionName));
        context.Services.AddHostedService<GrantManagerDbWarmupService>();
        context.Services.AddHostedService<StatusWorkflowPermissionCacheCleanupService>();
        context.Services.AddHostedService<OffHoursAccessRecordingService>();

        ConfgureFormsApiAuhentication(context);
        ConfigureAuthentication(context, configuration);
        ConfigurePolicies(context, configuration);
        ConfigureUrls(configuration);
        ConfigureBundles();
        ConfigureAutoMapper();
        ConfigureVirtualFileSystem(hostingEnvironment);
        ConfigureNavigationServices();
        context.Services.AddScoped<UserNavigationService>();
        context.Services.AddTransient<PageAccessFilter>();
        Configure<MvcOptions>(options => options.Filters.AddService<PageAccessFilter>());
        ConfigureAutoApiControllers();
        ConfigureSwaggerServices(context.Services);
        ConfigureUtils(context);
        ConfigureDataProtection(context, configuration);
        ConfigureMiniProfiler(context, configuration);
        ConfigureExceptionHandling(hostingEnvironment);

        // Trust forwarded client IP headers only from explicitly configured ingress/router addresses.
        // This ensures RemoteIpAddress reflects the real client IP only when the request came
        // through a known proxy, so IP-based checks such as the /metrics policy cannot be spoofed
        // by arbitrary internal callers.
        var knownForwardedHeaderProxies = configuration
            .GetSection("ForwardedHeaders:KnownProxies")
            .Get<string[]>() ?? Array.Empty<string>();
        var knownForwardedHeaderNetworks = configuration
            .GetSection("ForwardedHeaders:KnownNetworks")
            .Get<string[]>() ?? Array.Empty<string>();

        context.Services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = 1;
            options.KnownProxies.Clear();
            options.KnownIPNetworks.Clear();

            foreach (var proxy in knownForwardedHeaderProxies)
            {
                if (!string.IsNullOrWhiteSpace(proxy) && System.Net.IPAddress.TryParse(proxy, out var proxyAddress))
                {
                    options.KnownProxies.Add(proxyAddress);
                }
            }

            foreach (var network in knownForwardedHeaderNetworks)
            {
                if (!string.IsNullOrWhiteSpace(network) && System.Net.IPNetwork.TryParse(network, out var ipNetwork))
                {
                    options.KnownIPNetworks.Add(ipNetwork);
                }
            }

            if (options.KnownProxies.Count > 0 || options.KnownIPNetworks.Count > 0)
            {
                options.ForwardedHeaders |= ForwardedHeaders.XForwardedFor;
            }
        });

        Configure<AbpAntiForgeryOptions>(options =>
        {
            options.TokenCookie.Expiration = TimeSpan.FromHours(8);
            options.TokenCookie.SecurePolicy = CookieSecurePolicy.Always;
            options.TokenCookie.SameSite = SameSiteMode.Lax;
            options.TokenCookie.HttpOnly = false;
        });

        Configure<AbpClockOptions>(options =>
        {
            options.Kind = DateTimeKind.Utc;
        });

        Configure<AbpAuditingOptions>(options =>
        {
            options.EntityHistorySelectors.Add(
                new NamedTypeSelector(
                    "Abp.FullAuditedEntities",
                    type => typeof(IFullAuditedObject).IsAssignableFrom(type)
                )
            );

            options.IsEnabledForAnonymousUsers = true;
            options.IsEnabledForIntegrationServices = true; // Enable auditing for background jobs and message consumers

            options.EntityHistorySelectors.Add(
                new NamedTypeSelector(
                 "ExplictEntityAudit",
                 type =>
                 {

                     if (type.Name.Contains("Role", StringComparison.OrdinalIgnoreCase)
                        || type.Name.Contains("User", StringComparison.OrdinalIgnoreCase)
                        || type.Name.Contains("Permission", StringComparison.OrdinalIgnoreCase)
                        || type.Name.Contains("Payment", StringComparison.OrdinalIgnoreCase))
                     {
                         return true;
                     }
                     else
                     {
                         return false;
                     }
                 }
                )
            );

            options.EntityHistorySelectors.Add(
                new NamedTypeSelector(
                    "GrantManagerWorkflowEntities",
                    type => type == typeof(Assessments.Assessment)
                        || type == typeof(Applications.ApplicationAssignment)
                        || type == typeof(Applications.ApplicationFormVersion)
                )
            );

            options.EntityHistorySelectors.Add(
                new NamedTypeSelector(
                    "GrantManagerCoreEntities",
                    type => type == typeof(Applications.Applicant)
                        || type == typeof(Applications.Application)
                        || type == typeof(Applications.ApplicationContact)
                        || type == typeof(Applications.ApplicationFormSubmission)
                        || type == typeof(Applications.ApplicationLink)
                        || type == typeof(Applications.ApplicationScoresheetAnswers)
                        || type == typeof(Applications.ApplicationStatus)
                        || type == typeof(Assessments.Assessment)
                        || type == typeof(Intakes.Intake)
                        || type == typeof(Notifications.ScheduledNotification)
                )
            );
        });

        Configure<AbpSecurityLogOptions>(x =>
        {
            x.ApplicationName = "GrantManager";
        });

        Configure<AbpAspNetCoreAuditingOptions>(options =>
        {
            options.IgnoredUrls.AddIfNotContains("/healthz");
        });

        Configure<AbpErrorPageOptions>(options =>
        {
            options.ErrorViewUrls["404"] = "/Error?httpStatusCode=404";
            options.ErrorViewUrls["403"] = "/Error?httpStatusCode=403";
            options.ErrorViewUrls["500"] = "/Error?httpStatusCode=500";
        });

        Configure<SettingManagementPageOptions>(options =>
        {
            options.Contributors.Add(new TagManagementPageContributor());
        });

        context.Services.AddHealthChecks()
            .AddCheck<LiveHealthCheck>("live", tags: _liveHealthCheckTags);

        context.Services.AddHealthChecks()
            .AddCheck<ReadyHealthCheck>("ready", tags: _readyHealthCheckTags);

        context.Services.AddHealthChecks()
            .AddCheck<StartupHealthCheck>("startup", tags: _startupHealthCheckTags);

        Configure<SettingManagementPageOptions>(options =>
        {
            options.Contributors.Add(new ApplicationUiSettingPageContributor());
        });
    }

    private static void ConfigureDataProtection(ServiceConfigurationContext context, IConfiguration configuration)
    {
        /* The rest of the Redis Configuration happens in the application layer */
        if (!Convert.ToBoolean(configuration["DataProtection:IsEnabled"])) return;
        if (!Convert.ToBoolean(configuration["Redis:IsEnabled"])) return;

        // Configure Data Protection
        if (Convert.ToBoolean(configuration["DataProtection:IsEnabled"]) && Convert.ToBoolean(configuration["Redis:IsEnabled"]))
        {
            context.Services.AddDataProtection()
            .SetApplicationName("UnityGrantManagerWeb")
            .PersistKeysToStackExchangeRedis(
                () =>
                {
                    var multiplexer = context.Services.GetRequiredService<IConnectionMultiplexer>();
                    return multiplexer.GetDatabase();
                },
               "Unity-DataKeys");

            context.Services.AddSession(options =>
            {
                options.IdleTimeout = TimeSpan.FromHours(8);
            });
        }
    }

    private static void ConfigureUtils(ServiceConfigurationContext context)
    {
        context.Services.AddScoped<BrowserUtils>();
    }

    private static void ConfgureFormsApiAuhentication(ServiceConfigurationContext context)
    {
        context.Services.AddScoped<FormsApiTokenAuthFilter>();
        context.Services.AddScoped<IFormIdResolver, FormIdHeadersResolver>();
        context.Services.AddScoped<IFormIdResolver, FormIdQueryStringResolver>();
        context.Services.AddScoped<IFormIdResolver, FormIdRequestBodyResolver>();
        context.Services.AddScoped<IFormIdResolver, FormIdRouteResolver>();
    }

    private static void ConfigurePolicies(ServiceConfigurationContext context, IConfiguration configuration)
    {
        context.Services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, InternalNetworkHandler>();
        context.Services.AddSingleton<ExceptionNotificationThrottle>();
        context.Services.AddTransient<Volo.Abp.ExceptionHandling.IExceptionSubscriber, Middleware.AbpExceptionNotificationSubscriber>();
        
        context.Services.AddHttpClient<IBlameLookupService, GitHubBlameLookupService>()
            .ConfigureHttpClient(client =>
            {
                string pat =
                    Environment.GetEnvironmentVariable("GH_API_TOKEN")
                    ?? configuration["GH_API_TOKEN"]
                    ?? "";

                if (!string.IsNullOrWhiteSpace(pat))
                {
                    client.DefaultRequestHeaders.Authorization =
                        new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", pat);
                }
            });
        
        PolicyRegistrant.Register(context);
        PermissionOrPolicyRegistrant.Register(context);
    }

    private static void ConfigureAuthentication(ServiceConfigurationContext context, IConfiguration configuration)
    {
        context.Services.Configure<AbpClaimsPrincipalFactoryOptions>(options =>
        {
            options.IsDynamicClaimsEnabled = true; //set it "true" to enable "Dynamic Claims" or "false" to disable it.
        });

        // NOTE: AbpClaimTypes.Role must stay a DISTINCT claim type from UnityClaimsTypes.Role
        // ("client_roles"). ABP's dynamic claims refresh (AbpDynamicClaimsPrincipalContributorBase)
        // recomputes AbpClaimTypes.Role claims purely from the user's real DB IdentityUserRole
        // assignments and REPLACES (RemoveAll + re-add) whatever was there. Keycloak-only roles
        // (ITAdministrator/ITOperations) are never DB roles, so if the two claim types were unified,
        // every dynamic-claims refresh would wipe them out. Unifying them was tried as a cookie-size
        // optimization (one claim per role instead of two) but reverted for this reason.

        context.Services.AddAuthentication(options =>
        {
            options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
            options.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme;
        })
        .AddCookie(CookieAuthenticationDefaults.AuthenticationScheme, options =>
        {
            options.ExpireTimeSpan = TimeSpan.FromHours(8);
            options.SlidingExpiration = false;
            options.Events.OnSigningOut = async e => { await Task.CompletedTask; };
        })
        .AddOpenIdConnect(OpenIdConnectDefaults.AuthenticationScheme, options =>
        {
            options.SignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
            options.Authority = configuration["AuthServer:ServerAddress"] + "/realms/" + configuration["AuthServer:Realm"];
            options.RequireHttpsMetadata = Convert.ToBoolean(configuration["AuthServer:RequireHttpsMetadata"]);
            options.ResponseType = OpenIdConnectResponseType.Code;

            options.ClientId = configuration["AuthServer:ClientId"];
            options.ClientSecret = configuration["AuthServer:ClientSecret"];

            options.SaveTokens = false;
            options.GetClaimsFromUserInfoEndpoint = true;
            options.MaxAge = TimeSpan.FromHours(8);

            options.ClaimActions.MapClaimTypes();
            options.TokenValidationParameters = new TokenValidationParameters
            {
                RoleClaimType = UnityClaimsTypes.Role
            };

            options.Events.OnTokenResponseReceived = async (tokenReceivedContext) =>
            {
                await Task.CompletedTask;
            };

            options.Events.OnTokenValidated = async (tokenValidatedContext) =>
            {
                try
                {
                    var loginHandler = tokenValidatedContext.HttpContext.RequestServices.GetService<IdentityProfileLoginHandler>();
                    await loginHandler!.HandleAsync(tokenValidatedContext);
                }
                catch (NoGrantProgramsLinkedException)
                {
                    // Extend this to more custom handling if this is extended
                    tokenValidatedContext.HandleResponse();

                    await tokenValidatedContext.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                    await tokenValidatedContext.HttpContext.SignOutAsync(OpenIdConnectDefaults.AuthenticationScheme);

                    tokenValidatedContext.Response.Redirect("Account/NoGrantPrograms");
                }
            };
            options.Events.OnRedirectToIdentityProviderForSignOut = context =>
            {
                // Redirect to the IdP's logout endpoint
                var postLogoutRedirectUri = new Uri($"{context.Request.Scheme}://{context.Request.Host}{context.Request.PathBase}").AbsoluteUri;
                var idpLogoutUrl = $"{context.Options.Authority}/protocol/openid-connect/logout";

                var uri = new UriBuilder(idpLogoutUrl)
                {
                    Query = $"client_id={context.Options.ClientId}&post_logout_redirect_uri={Uri.EscapeDataString(postLogoutRedirectUri)}"
                };

                context.Response.Redirect(uri.ToString());
                context.HandleResponse(); // Suppress the default processing
                return Task.CompletedTask;
            };
            if (Convert.ToBoolean(configuration["AuthServer:IsBehindTlsTerminationProxy"])
                || Convert.ToBoolean(configuration["AuthServer:SpecifyOidcParameters"]))
            {
                // Rewrite OIDC redirect URI on OpenShift (Staging, Production) environments or if requested
                options.Events.OnRedirectToIdentityProvider = context =>
                {
                    var host = context.Request.Host;
                    var explicitIn = configuration["AuthServer:OidcSignin"] ?? $"https://{host}/signin-oidc";
                    context.ProtocolMessage.SetParameter("redirect_uri", explicitIn);

                    if (!string.IsNullOrEmpty(configuration["AuthServer:IdpHint"]))
                    {
                        context.ProtocolMessage.SetParameter(configuration["AuthServer:IdpHintKey"], configuration["AuthServer:IdpHint"]);
                    }

                    return Task.CompletedTask;
                };

                options.Events.OnRedirectToIdentityProviderForSignOut = ctx =>
                {
                    var host = ctx.Request.Host;
                    var explicitCallback = configuration["AuthServer:OidcSignoutCallback"] ?? $"https://{host}/signout-callback-oidc";
                    ctx.ProtocolMessage.SetParameter("post_logout_redirect_uri", explicitCallback);

                    return Task.CompletedTask;
                };
            }
            else
            {
                //// Change OIDC cookie policies when developing locally
                // Allows http://localhost to work on Chromium and Edge.
                options.ProtocolValidator.RequireNonce = false;
                options.CorrelationCookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
                options.CorrelationCookie.SameSite = SameSiteMode.Unspecified;
            }
        });
    }

    private void ConfigureUrls(IConfiguration configuration)
    {
        Configure<AppUrlOptions>(options =>
        {
            options.Applications["MVC"].RootUrl = configuration["App:SelfUrl"];
        });
    }

    private void ConfigureBundles()
    {
        Configure<AbpBundlingOptions>(options =>
        {
            options.Mode = BundlingMode.BundleAndMinify;
            options.MinificationIgnoredFiles.Add("/js/notifications-realtime-client.js");
            options.MinificationIgnoredFiles.Add("/Pages/UnityMessaging/Index.js");
            options
                .StyleBundles
                .Configure(UnityThemeUX2Bundles.Styles.Global, bundle =>
                {
                    bundle.AddFiles("/global-styles.css");
                    bundle.AddFiles("/css/notifications-realtime-widget.css");
                });

            options.StyleBundles.Configure(
                NotificationsBundles.Styles.Notifications,
                bundle =>
                {
                    bundle.AddContributors(typeof(NotificationsStyleBundleContributor));
                });

            options.ScriptBundles.Configure(
                UnityThemeUX2Bundles.Scripts.Global,
                bundle =>
                {
                    bundle.AddContributors(typeof(NotificationsScriptBundleContributor));
                });
        });
    }

    private void ConfigureAutoMapper()
    {
        // Mapperly mappers in this assembly are auto-discovered by
        // AbpMapperlyConventionalRegistrar. No explicit registration required.
    }

    private void ConfigureVirtualFileSystem(IWebHostEnvironment hostingEnvironment)
    {
        if (!hostingEnvironment.IsProduction())
        {
            Configure<AbpVirtualFileSystemOptions>(options =>
            {
                options.FileSets.ReplaceEmbeddedByPhysical<GrantManagerDomainModule>(Path.Combine(hostingEnvironment.ContentRootPath, $"..{Path.DirectorySeparatorChar}Unity.GrantManager.Domain"));
                options.FileSets.ReplaceEmbeddedByPhysical<GrantManagerApplicationContractsModule>(Path.Combine(hostingEnvironment.ContentRootPath, $"..{Path.DirectorySeparatorChar}Unity.GrantManager.Application.Contracts"));
                options.FileSets.ReplaceEmbeddedByPhysical<GrantManagerApplicationModule>(Path.Combine(hostingEnvironment.ContentRootPath, $"..{Path.DirectorySeparatorChar}Unity.GrantManager.Application"));
                options.FileSets.ReplaceEmbeddedByPhysical<GrantManagerWebModule>(hostingEnvironment.ContentRootPath);
            });
        }
    }

    // Exception details (type names and inner exception text) reach the browser only in the
    // Development environment, which covers local runs and the dev and dev2 deployments.
    // ABP applies this setting to the whole application. Stack traces are never sent.
    // Errors users need to see must be UserFriendlyException or a BusinessException with a
    // localized error code.
    private void ConfigureExceptionHandling(IWebHostEnvironment hostingEnvironment)
    {
        Configure<AbpExceptionHandlingOptions>(options =>
        {
            options.SendExceptionsDetailsToClients = hostingEnvironment.IsDevelopment();
            options.SendStackTraceToClients = false;
        });
    }

    private void ConfigureNavigationServices()
    {
        Configure<AbpNavigationOptions>(options =>
        {
            options.MenuContributors.Add(new GrantManagerMenuContributor());
        });
    }

    private void ConfigureAutoApiControllers()
    {
        Configure<AbpAspNetCoreMvcOptions>(options =>
        {
            options.ConventionalControllers.Create(typeof(GrantManagerApplicationModule).Assembly);
            options.ConventionalControllers.Create(typeof(PaymentsApplicationModule).Assembly);
        });
    }

    private static void ConfigureSwaggerServices(IServiceCollection services)
    {
        services.AddAbpSwaggerGen(
            options =>
            {
                options.SwaggerDoc("v1", new OpenApiInfo { Title = "GrantManager API", Version = "v1" });
                options.DocInclusionPredicate((docName, description) => true);
                options.CustomSchemaIds(type => type.FullName);
                options.OperationFilter<ApiTokenAuthorizationHeaderParameter>();
                options.AddSecurityDefinition("ApiKey", new OpenApiSecurityScheme
                {
                    Name = AuthConstants.ApiKeyHeader,
                    Description = "Authorization by x-api-key inside request's header",
                    In = ParameterLocation.Header,
                    Type = SecuritySchemeType.ApiKey,
                    Scheme = "ApiKeyScheme"
                });
                options.SchemaFilter<Swagger.ApplicantProfileDataSchemaFilter>();
            }
        );
    }

    private static bool IsUserAuthenticated(HttpRequest request)
    {
        var currentUser = request.HttpContext.RequestServices.GetRequiredService<ICurrentUser>();
        return currentUser?.IsAuthenticated ?? false;
    }

    private static bool IsProfilingAllowed(IWebHostEnvironment env, IConfiguration configuration) =>
        !configuration.GetValue("MiniProfiler:Disabled", false) && (env.IsDevelopment() || env.IsEnvironment("Test"));

    private static void ConfigureMiniProfiler(ServiceConfigurationContext context, IConfiguration configuration)
    {
        if (!IsProfilingAllowed(context.Services.GetHostingEnvironment(), configuration))
        {
            return;
        }

        context.Services.Configure<AbpLayoutHookOptions>(options =>
        {
            options.Add(LayoutHooks.Body.Last, typeof(MiniProfilerViewComponent));
        });

        context.Services.AddMiniProfiler(options =>
        {
            options.RouteBasePath = configuration.GetValue("MiniProfiler:RouteBasePath", "/profiler");
            options.EnableMvcViewProfiling = configuration.GetValue("MiniProfiler:ViewProfiling", true);
            options.EnableMvcFilterProfiling = configuration.GetValue("MiniProfiler:FilterProfiling", true);
            options.TrackConnectionOpenClose = configuration.GetValue("MiniProfiler:TrackConnectionOpenClose", true);
            // Optional MiniProfiler Debug Mode - Heavy Memory Use - Not Recommended
            options.EnableDebugMode = configuration.GetValue("MiniProfiler:DebugMode", false);

            ((MemoryCacheStorage)options.Storage).CacheDuration
                = TimeSpan.FromMinutes(configuration.GetValue("MiniProfiler:CacheDuration", 30));

            options.PopupRenderPosition = StackExchange.Profiling.RenderPosition.Right;
            options.PopupStartHidden = true;
            options.PopupToggleKeyboardShortcut = configuration.GetValue("MiniProfiler:PopupToggleKeyboardShortcut", "Alt+P") ?? "Alt+P";
            options.PopupShowTimeWithChildren = true;
            options.ShowControls = true;
            options.PopupShowTrivial = true;

            options.SqlFormatter = new StackExchange.Profiling.SqlFormatters.InlineFormatter();
            options.ColorScheme = ColorScheme.Dark;

            options.IgnoredPaths.AddIfNotContains("/libs/");
            options.IgnoredPaths.AddIfNotContains("/themes/");
            options.IgnoredPaths.AddIfNotContains("/profiler/");
            options.IgnoredPaths.AddIfNotContains("/Abp/");
            options.IgnoredPaths.AddIfNotContains("/Index");

            options.ShouldProfile = (request) =>
                !request.Path.Equals("/")
                && !request.Path.StartsWithSegments("/profiler")
                && !request.Path.StartsWithSegments("/healthz")
                && !request.Path.StartsWithSegments("/api/chefs");

            options.UserIdProvider = static (request) =>
            {

                var currentUser = request.HttpContext.RequestServices.GetRequiredService<ICurrentUser>();
                return currentUser?.FindClaimValue("idir_username") ?? "NO_USERNAME";
            };

            options.ResultsAuthorize = IsUserAuthenticated;
            options.ResultsListAuthorize = IsUserAuthenticated;

        }).AddEntityFramework();
    }

    public override void OnApplicationInitialization(ApplicationInitializationContext context)
    {
        var app = context.GetApplicationBuilder();
        var env = context.GetEnvironment();
        var configuration = context.GetConfiguration();

        ErrorCountingLoggerSink.SetScopeFactory(
            app.ApplicationServices.GetRequiredService<IServiceScopeFactory>());

        if (!env.IsProduction())
        {
            IdentityModelEventSource.ShowPII = true;
        }

        // Rewrite RemoteIpAddress from X-Forwarded-For before any IP-based checks run.
        // Trusted networks are configured in ConfigureServices above.
        app.UseForwardedHeaders();

        app.UseAbpRequestLocalization();

        if (env.IsProduction() || env.IsStaging())
        {
            app.UseStatusCodePagesWithReExecute("/Error", "?httpStatusCode={0}");
            app.UseErrorPage();
        }
        else
        {
            app.UseDeveloperExceptionPage();
        }

        if (Convert.ToBoolean(configuration["AuthServer:IsBehindTlsTerminationProxy"]))
        {
            app.UseCookiePolicy(new CookiePolicyOptions
            {
                HttpOnly = HttpOnlyPolicy.Always,
                Secure = CookieSecurePolicy.Always,
                MinimumSameSitePolicy = SameSiteMode.None,
                OnAppendCookie = cookieContext =>
                {
                    if (cookieContext.CookieName.Equals("XSRF-TOKEN"))
                    {
                        cookieContext.CookieOptions.HttpOnly = false;
                        cookieContext.CookieOptions.SameSite = SameSiteMode.Lax;
                    }
                }
            });
        }

        app.UseCorrelationId();
        app.UseStaticFiles();
        app.UseMiddleware<RequestCancellationMiddleware>();
        app.UseMiddleware<ExceptionCounterMiddleware>();
        app.UseRouting();
        app.UseHttpMetrics();
        app.UseAuthentication();

        if (MultiTenancyConsts.IsEnabled)
        {
            app.UseMultiTenancy();
        }

        app.UseUnitOfWork();
        app.UseDynamicClaims();
        app.UseMiddleware<OffHoursAccessMiddleware>();
        app.UseAuthorization();
        app.UseMiddleware<TimezoneMiddleware>();
        if (IsProfilingAllowed(env, configuration))
        {
            app.UseMiniProfiler();
        }
        app.UseSwagger();
        app.UseAbpSwaggerUI(options =>
        {
            options.SwaggerEndpoint("/swagger/v1/swagger.json", "GrantManager API");
        });
        app.UseAuditing();
        app.UseAbpSerilogEnrichers();
        app.UseMiddleware<OnboardingRedirectMiddleware>();
        app.UseConfiguredEndpoints(endpoints =>
        {
            endpoints.MapMetrics().RequireAuthorization(Unity.GrantManager.Web.Identity.Policy.PolicyRegistrant.MetricsAccessPolicy);
        });

        var supportedCultures = new[]
        {
            new CultureInfo("en-CA")
        };
        app.UseAbpRequestLocalization(options =>
        {
            options.DefaultRequestCulture = new RequestCulture("en-CA");
            options.SupportedCultures = supportedCultures;
            options.SupportedUICultures = supportedCultures;
        });

        // If both Redis and Data Protection are enabled then we can enable this session middleware
        if (Convert.ToBoolean(configuration["Redis:IsEnabled"])
            && Convert.ToBoolean(configuration["DataProtection:IsEnabled"]))
        {
            app.UseSession();
        }
    }
}
