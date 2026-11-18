using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TourismMvc.Controllers;
using TourismMvc.Data;
using TourismMvc.Helpers;
using TourismMvc.Localization;
using TourismMvc.Models.Entities;
using TourismMvc.Models.ViewModels;
using TourismMvc.Security;
using TourismMvc.Services;

AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
var root = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "TourismMvc"));
var config = new ConfigurationBuilder().SetBasePath(root).AddJsonFile("appsettings.json").AddJsonFile("appsettings.Development.json", true).Build();
var connection = new NpgsqlConnectionStringBuilder(config.GetConnectionString("Default"));
var migration = await File.ReadAllTextAsync(Path.Combine(root,"Data/booking_confirmed.sql"));
void Check(bool ok, string message) { if (!ok) throw new Exception(message); Console.WriteLine("PASS " + message); }

if (args.Contains("--upgrade"))
{
    await using var live = new NpgsqlConnection(connection.ConnectionString);
    await live.OpenAsync();
    await using (var snapshot = new NpgsqlCommand("SELECT coalesce(json_agg(row_to_json(s)), '[]'::json)::text FROM (SELECT bookingid, booking_status, reserved_seats, seats_released FROM bookings ORDER BY bookingid) s", live))
    {
        var backup = (string)(await snapshot.ExecuteScalarAsync())!;
        await File.WriteAllTextAsync(Path.Combine(root,"../artifacts/booking-only/status-before-"+DateTime.UtcNow.ToString("yyyyMMddHHmmss")+".json"),backup);
    }
    await using var command = new NpgsqlCommand(migration, live);
    await command.ExecuteNonQueryAsync();
    Console.WriteLine("Booking schema upgraded; historical records retained.");
    return;
}

var schema = "booking_only_" + Guid.NewGuid().ToString("N");
await using var adminConnection = new NpgsqlConnection(connection.ConnectionString);
await adminConnection.OpenAsync();
await using (var create = new NpgsqlCommand($"CREATE SCHEMA {schema}", adminConnection)) await create.ExecuteNonQueryAsync();
connection.SearchPath = schema;
var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connection.ConnectionString).Options;
try
{
    await using var db = new AppDbContext(options);
    await db.Database.ExecuteSqlRawAsync(db.Database.GenerateCreateScript());
    await db.Database.ExecuteSqlRawAsync(migration);
    var branch = new BranchContact { BranchName = "Isolated branch", Phone = "0901234567", Email = "branch@example.invalid", Address = "Fixture address" };
    var policy = new PolicyTemplate { TemplateName = "Isolated policy", Contact = branch, CancellationRules = "Fixture cancellation terms" };
    var north = new Location { LocationName = "Hà Nội", Slug = "fixture-north", Region = Region.NORTH };
    var south = new Location { LocationName = "Đà Nẵng", Slug = "fixture-south", Region = Region.CENTRAL };
    var tour = new Tour { TourCode = "BOOKING-ONLY-CHECK", TourName = "Tour kiểm thử đặt chỗ", Duration = "3 ngày", Transportation = "Xe khách", Attractions = "Fixture", StartLocation = north, EndLocation = south };
    var when = BookingTime.Now(TimeProvider.System).Date.AddMonths(2);
    TourDeparture Departure(int slots, int day) => new() {
        Tour = tour, PolicyTemplate = policy, DepartureDate = when.AddDays(day), AvailableSlots = slots, TourGuideInfo = "Fixture guide",
        Pricings = [new() { PassengerType = PassengerType.ADULT, OriginalPrice = 1000000, AgeDescription = "Adult" },
                    new() { PassengerType = PassengerType.CHILD, OriginalPrice = 500000, AgeDescription = "Child" },
                    new() { PassengerType = PassengerType.INFANT, OriginalPrice = 100000, AgeDescription = "Infant" }]
    };
    var main = Departure(5, 0); var race = Departure(1, 1); var past = Departure(2, 2); past.DepartureDate = when.AddYears(-1);
    var password = "FixtureAa1!";
    var admin = new User { Email = "admin@example.invalid", FullName = "Fixture Admin", Password = BCrypt.Net.BCrypt.HashPassword(password), Role = Role.ADMIN, Status = true, IsEmailVerified = true };
    var customer = new User { Email = "customer@example.invalid", FullName = "Fixture Customer", Password = BCrypt.Net.BCrypt.HashPassword(password), Role = Role.CUSTOMER, Status = true, IsEmailVerified = true };
    db.Departures.AddRange(main, race, past); db.Users.AddRange(admin, customer); await db.SaveChangesAsync();
    db.ChangeTracker.Clear();

    var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = root, ApplicationName = typeof(BookingController).Assembly.GetName().Name });
    builder.WebHost.UseUrls("http://127.0.0.1:5056");
    builder.Logging.ClearProviders();
    builder.Services.AddSingleton(TimeProvider.System);
    builder.Services.AddDbContext<AppDbContext>(o => o.UseNpgsql(connection.ConnectionString));
    builder.Services.AddSingleton<UserTranslationCatalog>(); builder.Services.AddScoped<UserText>(); builder.Services.AddHttpContextAccessor();
    builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
    builder.Services.AddControllersWithViews(o => o.Filters.Add<UserLocalizationFilter>());
    builder.Services.AddScoped<IAccountService, AccountService>(); builder.Services.AddScoped<AccountCookieEvents>();
    builder.Services.AddScoped<IBookingOrderService, BookingOrderService>(); builder.Services.AddSingleton<BookingSubmissionProtector>();
    builder.Services.AddScoped<IAdminBookingService, AdminBookingService>(); builder.Services.AddScoped<IAdminUserService, AdminUserService>();
    builder.Services.AddScoped<IDepartureService, DepartureService>(); builder.Services.AddScoped<IPublicTourDetailService, PublicTourDetailService>();
    builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o => { o.LoginPath = "/login"; o.AccessDeniedPath = "/access-denied"; o.EventsType = typeof(AccountCookieEvents); });
    builder.Services.AddAuthorization();
    builder.Services.AddRateLimiter(o => o.AddFixedWindowLimiter("account", policy => { policy.PermitLimit = 100; policy.Window = TimeSpan.FromMinutes(1); }));
    await using var app = builder.Build();
    app.UseDeveloperExceptionPage(); app.UseStaticFiles(); app.UseRouting();
    app.UseRequestLocalization(new RequestLocalizationOptions { DefaultRequestCulture = new("en"), SupportedCultures = [new("en"), new("vi")], SupportedUICultures = [new("en"), new("vi")], RequestCultureProviders = [new CookieRequestCultureProvider { CookieName = ".TourismMvc.Language" }] });
    app.UseAuthentication(); app.UseAuthorization(); app.UseRateLimiter();
    app.MapControllers(); app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
    if (args.Contains("--serve")) app.MapPost("/__fixture/stop", () => { app.Lifetime.StopApplication(); return Results.Ok(); });
    await app.StartAsync();
    if (args.Contains("--serve")) {
        await File.WriteAllTextAsync(Path.Combine(root,"../artifacts/booking-only/fixture.json"), System.Text.Json.JsonSerializer.Serialize(new { code = tour.TourCode, departureId = main.DepartureID, date = main.DepartureDate.ToString("yyyy-MM-dd") }));
        Console.WriteLine("Isolated preview http://127.0.0.1:5056/order-booking?tourCode="+tour.TourCode+"&departureId="+main.DepartureID);
        await app.WaitForShutdownAsync(); return;
    }
    HttpClient Client() => new(new HttpClientHandler { AllowAutoRedirect = false, CookieContainer = new() }) { BaseAddress = new("http://127.0.0.1:5056") };
    string Field(string html, string name) => WebUtility.HtmlDecode(Regex.Match(html,"name=\""+Regex.Escape(name)+"\"[^>]*value=\"([^\"]*)\"").Groups[1].Value);
    async Task<string> Page(HttpClient c, string path) { var r = await c.GetAsync(path); var body = await r.Content.ReadAsStringAsync(); Check(r.IsSuccessStatusCode,path+(r.IsSuccessStatusCode?"":" "+body)); return body; }
    string OrderUrl(int id) => "/order-booking?tourCode=" + tour.TourCode + "&departureId=" + id;
    Dictionary<string,string> Form(string page, int id, params string[] types) {
        var form = new Dictionary<string,string> { ["__RequestVerificationToken"] = Field(page,"__RequestVerificationToken"), ["Input.SubmissionToken"] = Field(page,"Input.SubmissionToken"), ["Input.TourCode"] = tour.TourCode, ["Input.DepartureId"] = id.ToString(), ["Input.ContactFullName"] = "Booking Fixture", ["Input.ContactEmail"] = "guest@example.invalid", ["Input.ContactPhone"] = "0901234567", ["Input.ContactAddress"] = "Fixture address", ["Input.AgreeToPolicy"] = "true", ["Input.TotalPrice"] = "1" };
        for (var i=0;i<types.Length;i++) {
            var prefix = $"Input.Passengers[{i}].";
            form[prefix+"PassengerType"] = types[i]; form[prefix+"FullName"] = "Fixture Passenger"; form[prefix+"Gender"] = "Nữ";
            form[prefix+"DateOfBirth"] = when.AddYears(types[i]=="ADULT"?-30:types[i]=="CHILD"?-7:-1).ToString("yyyy-MM-dd");
        }
        return form;
    }
    async Task SignIn(HttpClient client, string email) {
        var page = await Page(client,"/login");
        var login = await client.PostAsync("/login",new FormUrlEncodedContent(new Dictionary<string,string> { ["Email"] = email, ["Password"] = password, ["__RequestVerificationToken"] = Field(page,"__RequestVerificationToken") }));
        Check(login.StatusCode==HttpStatusCode.Redirect,"fixture sign-in "+email);
    }
    using var guest = Client();
    var order = await Page(guest,OrderUrl(main.DepartureID));
    Check(order.Contains("Complete booking") && !Regex.IsMatch(order,"vnpay|payment|thanh toán",RegexOptions.IgnoreCase),"booking page has no payment step, modal or footer");
    Check((await guest.PostAsync("/order-booking",new FormUrlEncodedContent(new Dictionary<string,string>()))).StatusCode==HttpStatusCode.BadRequest,"antiforgery required");
    var invalid = Form(order,main.DepartureID,"ADULT"); invalid["Input.AgreeToPolicy"] = "false";
    var rejected = await guest.PostAsync("/order-booking",new FormUrlEncodedContent(invalid));
    Check(rejected.StatusCode==HttpStatusCode.OK && !await db.Bookings.AnyAsync(),"validation does not create booking");
    invalid = Form(order,main.DepartureID,"ADULT"); invalid["Input.SubmissionToken"] = "tampered";
    await guest.PostAsync("/order-booking",new FormUrlEncodedContent(invalid)); Check(!await db.Bookings.AnyAsync(),"tampered submission rejected");
    var form = Form(order,main.DepartureID,"ADULT","CHILD","INFANT");
    var result = await guest.PostAsync("/order-booking",new FormUrlEncodedContent(form));
    Check(result.StatusCode==HttpStatusCode.Redirect && result.Headers.Location!.OriginalString.StartsWith("/booking/complete/"),"booking goes directly to confirmation");
    var saved = await db.Bookings.AsNoTracking().Include(b=>b.Passengers).SingleAsync();
    Check(saved.BookingStatus==BookingStatus.CONFIRMED && saved.TotalPrice==1600000 && saved.ReservedSeats==2 && saved.Passengers.Count==3,"immediate confirmation, server prices and infant seat handling");
    Check(await db.Departures.Where(d=>d.DepartureID==main.DepartureID).Select(d=>d.AvailableSlots).SingleAsync()==3,"seats reserved once");
    var repeat = await guest.PostAsync("/order-booking",new FormUrlEncodedContent(form));
    Check(repeat.Headers.Location==result.Headers.Location && await db.Bookings.CountAsync()==1,"repeat submit is idempotent");
    var receipt = await Page(guest,result.Headers.Location!.OriginalString);
    Check(receipt.Contains("Booking successful") && receipt.Contains("Confirmed") && !Regex.IsMatch(receipt,"vnpay|payment|thanh toán",RegexOptions.IgnoreCase),"successful receipt has no payment dependencies");
    using var outsider = Client(); Check((await outsider.GetAsync(result.Headers.Location)).StatusCode==HttpStatusCode.NotFound,"receipt privacy preserved");
    foreach (var path in new[]{"/admin/payments","/payment/vnpay/return","/payment/vnpay/ipn",result.Headers.Location+"/status"})
        Check((await guest.GetAsync(path)).StatusCode==HttpStatusCode.NotFound,"removed endpoint "+path);
    foreach (var path in new[]{result.Headers.Location+"/pay",result.Headers.Location+"/refresh","/admin/bookings/"+saved.BookingID+"/confirm","/admin/bookings/"+saved.BookingID+"/refresh-payment"})
        Check((await guest.PostAsync(path,new FormUrlEncodedContent(form))).StatusCode==HttpStatusCode.NotFound,"removed action "+path);
    using var owner = Client(); await SignIn(owner,customer.Email);
    var owned = await owner.PostAsync("/order-booking",new FormUrlEncodedContent(Form(await Page(owner,OrderUrl(main.DepartureID)),main.DepartureID,"ADULT")));
    Check(owned.StatusCode==HttpStatusCode.Redirect,"authenticated booking succeeds");
    var ownedCode = owned.Headers.Location!.OriginalString.Split('/').Last();
    Check(await db.Bookings.AnyAsync(b=>b.BookingCode==ownedCode && b.UserId==customer.UserID && b.BookingStatus==BookingStatus.CONFIRMED),"authenticated booking ownership");
    await Page(owner,owned.Headers.Location.OriginalString); Check((await outsider.GetAsync(owned.Headers.Location)).StatusCode==HttpStatusCode.NotFound,"owner receipt protected");
    using var a = Client(); using var b = Client();
    var raceA = Form(await Page(a,OrderUrl(race.DepartureID)),race.DepartureID,"ADULT"); var raceB = Form(await Page(b,OrderUrl(race.DepartureID)),race.DepartureID,"ADULT");
    var races = await Task.WhenAll(a.PostAsync("/order-booking",new FormUrlEncodedContent(raceA)),b.PostAsync("/order-booking",new FormUrlEncodedContent(raceB)));
    Check(races.Count(r=>r.StatusCode==HttpStatusCode.Redirect)==1 && await db.Bookings.CountAsync(x=>x.DepartureId==race.DepartureID)==1 && await db.Departures.Where(d=>d.DepartureID==race.DepartureID).Select(d=>d.AvailableSlots).SingleAsync()==0,"last seat cannot be overbooked concurrently");
    using var staff = Client(); await SignIn(staff,admin.Email);
    var listing = await Page(staff,"/admin/bookings");
    Check(listing.Contains("Confirmed") && !Regex.IsMatch(listing,"vnpay|payment|thanh toán",RegexOptions.IgnoreCase),"admin listing and navigation have no payments");
    var details = await Page(staff,"/admin/bookings/"+saved.BookingID);
    Check(details.Contains("cancel-booking") && !details.Contains("confirm-booking") && !Regex.IsMatch(details,"vnpay|payment|thanh toán",RegexOptions.IgnoreCase),"admin details allow booking cancellation without payment confirmation");
    var cancel = await Page(staff,"/admin/bookings/"+saved.BookingID+"/cancel");
    var cancellation = new Dictionary<string,string> { ["__RequestVerificationToken"] = Field(cancel,"__RequestVerificationToken"), ["ExpectedStatus"] = "CONFIRMED", ["ReturnUrl"] = "/admin/bookings" };
    var cancelled = await staff.PostAsync("/admin/bookings/"+saved.BookingID+"/cancel",new FormUrlEncodedContent(cancellation));
    Check(cancelled.StatusCode==HttpStatusCode.Redirect && await db.Bookings.AnyAsync(x=>x.BookingID==saved.BookingID && x.BookingStatus==BookingStatus.CANCELLED && x.SeatsReleased),"admin cancellation succeeds");
    var after = await db.Departures.Where(d=>d.DepartureID==main.DepartureID).Select(d=>d.AvailableSlots).SingleAsync();
    Check(after==4,"cancellation releases the exact reserved seats");
    await staff.PostAsync("/admin/bookings/"+saved.BookingID+"/cancel",new FormUrlEncodedContent(cancellation));
    Check(await db.Departures.Where(d=>d.DepartureID==main.DepartureID).Select(d=>d.AvailableSlots).SingleAsync()==after,"repeat cancellation never releases seats twice");
    var viOrder = await Page(guest,OrderUrl(main.DepartureID));
    await guest.PostAsync("/language",new FormUrlEncodedContent(new Dictionary<string,string>{["__RequestVerificationToken"]=Field(viOrder,"__RequestVerificationToken"),["culture"]="vi",["returnUrl"]="/order-booking"}));
    var vietnamese=WebUtility.HtmlDecode(await Page(guest,OrderUrl(main.DepartureID)));
    Check(vietnamese.Contains("Hoàn tất đặt tour") && !vietnamese.Contains("thanh toán"),"Vietnamese booking flow");

    // Exercise the upgrade on historical status strings in the isolated schema.
    var initialCount = await db.Bookings.CountAsync();
    await db.Database.ExecuteSqlRawAsync("ALTER TABLE bookings DROP CONSTRAINT bookings_booking_status_check; ALTER TABLE bookings ADD COLUMN payment_deadline timestamp; CREATE TABLE archived_gateway_history (id int); INSERT INTO archived_gateway_history VALUES (1);");
    await db.Database.ExecuteSqlRawAsync("UPDATE bookings SET booking_status = CASE WHEN seats_released THEN 'EXPIRED' ELSE 'PENDING_PAYMENT' END;");
    await db.Database.ExecuteSqlRawAsync(migration); await db.Database.ExecuteSqlRawAsync(migration);
    Check(await db.Bookings.CountAsync()==initialCount && await db.Bookings.CountAsync(x=>x.BookingStatus==BookingStatus.CANCELLED)==1,"schema upgrade preserves records and cancelled states, supports repeat execution");
    Check(await db.Database.SqlQueryRaw<int>("SELECT count(*)::int AS \"Value\" FROM archived_gateway_history").SingleAsync()==1,"historical tables are retained");
    await app.StopAsync();
    Console.WriteLine("All booking-only checks passed.");
}
finally
{
    // The name is generated above, never taken from a user or production schema.
    if (!Regex.IsMatch(schema,"^booking_only_[a-f0-9]{32}$")) throw new Exception("Invalid isolated schema name");
    NpgsqlConnection.ClearAllPools();
    await using var drop = new NpgsqlCommand($"DROP SCHEMA {schema} CASCADE",adminConnection);
    await drop.ExecuteNonQueryAsync();
    Console.WriteLine("Isolated schema removed.");
}
