using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

public static class StartupHook
{
    public static void Initialize() => DiagnosticListener.AllListeners.Subscribe(new Observer<DiagnosticListener>(listener => {
        if (listener.Name == "Microsoft.Extensions.Hosting") listener.Subscribe(new Observer<KeyValuePair<string, object?>>(e => {
            if (e.Key == "HostBuilt" && e.Value is IHost host)
                host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStarted.Register(() => Inspect(host));
        }));
    }));
    static void Inspect(IHost host)
    {
        try
        {
            var endpoints = host.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToArray();
            var actions = endpoints.Select(e => (e, a: e.Metadata.GetMetadata<ControllerActionDescriptor>())).Where(x => x.a != null).ToArray();
            var routes = actions.Select(x => new {
                route=x.e.RoutePattern.RawText, methods=x.e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? [], order=x.e.Order,
                controller=x.a!.ControllerTypeInfo.FullName, action=x.a.MethodInfo.Name, declaringType=x.a.MethodInfo.DeclaringType?.FullName,
                authorize=x.e.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(a=>new { a.Policy, a.Roles, a.AuthenticationSchemes }),
                anonymous=x.e.Metadata.GetMetadata<IAllowAnonymous>() != null,
                parameters=x.a.Parameters.Select(p=>new { p.Name, type=p.ParameterType.FullName, source=p.BindingInfo?.BindingSource?.Id })
            }).OrderBy(x=>x.route).ThenBy(x=>x.action).ToArray();
            var controllers = actions.GroupBy(x=>x.a!.ControllerTypeInfo.FullName).OrderBy(g=>g.Key).Select(g=> {
                try
                {
                    using var scope=host.Services.CreateScope();
                    var ctx=new ControllerContext { ActionDescriptor=g.First().a!, HttpContext=new DefaultHttpContext { RequestServices=scope.ServiceProvider } };
                    var factory=scope.ServiceProvider.GetRequiredService<IControllerFactory>();
                    var c=factory.CreateController(ctx);
                    factory.ReleaseController(ctx,c);
                    return new { controller=g.Key, ok=true, error=(string?)null };
                }
                catch(Exception ex)
                {
                    var error=ex.GetBaseException();
                    // Only synthetic settings are allowed by the launcher; preserve diagnostic types, not values.
                    var message=error.Message.StartsWith("Unable to resolve service for type '", StringComparison.Ordinal) ||
                        error.Message.StartsWith("No service for type '", StringComparison.Ordinal) ||
                        error.Message.StartsWith("Missing committee configuration:", StringComparison.Ordinal) ||
                        error.Message == "Security:DefaultTenantName is not configured." ? error.Message : error.GetType().FullName;
                    return new { controller=g.Key, ok=false, error=message };
                }
            }).ToArray();
            var path=Environment.GetEnvironmentVariable("SEM_AUDIT_OUT")!;
            File.WriteAllText(path+".tmp", JsonSerializer.Serialize(new {routes,controllers,nonMvc=endpoints.Where(e=>e.Metadata.GetMetadata<ControllerActionDescriptor>()==null).Select(e=>e.RoutePattern.RawText)}, new JsonSerializerOptions {WriteIndented=true}));
            File.Move(path+".tmp",path,true);
        }
        catch(Exception ex) { Console.Error.WriteLine("SEM_AUDIT_FAILURE: " + ex.GetType().Name); }
    }
    sealed class Observer<T>(Action<T> onNext) : IObserver<T>
    {
        public void OnNext(T value) => onNext(value);
        public void OnCompleted() { }
        public void OnError(Exception error) { }
    }
}
