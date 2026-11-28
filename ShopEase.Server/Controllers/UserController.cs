using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using ShopEase.Server.Data;
using ShopEase.Shared.Models;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System;
using ShopEase.Shared.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;
using ShopEase.Server.Services;
using ShopEase.Shared.Events;
using Microsoft.VisualBasic;
using System.Diagnostics.Tracing;

namespace ShopEase.Server.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class UserController : ControllerBase
    {
        private readonly ShopDbContext _context;
        private readonly IConfiguration _config;
        private readonly IPasswordHasher<User> _hasher;
        private readonly ILogger<UserController> _logger;
        private readonly RabbitMqPublisher _publisher;

        public UserController(ShopDbContext context, IConfiguration config, IPasswordHasher<User> hasher, ILogger<UserController> logger, RabbitMqPublisher publisher)
        {
            _context = context;
            _config = config;
            _hasher = hasher;
            _logger = logger;
            _publisher = publisher;
        }


    private bool IsSelfOrAdmin(int targetUserId)    // Check if the current user is the same as the target user or has an Admin role
{
    var userIdClaim = User.FindFirst("userId")?.Value;
    var roleClaim = User.FindFirst(ClaimTypes.Role)?.Value;

    if (string.IsNullOrEmpty(userIdClaim))
        return false;

    int currentUserId = int.Parse(userIdClaim);

    // ✅ Allow if self or admin
    return currentUserId == targetUserId || roleClaim == "Admin";
}

        private void LogAccess(string endpointName)
        {
            var userIdClaim = User.FindFirst("userId")?.Value ?? "unknown";
            var emailClaim = User.FindFirst(ClaimTypes.Name)?.Value ?? User.FindFirst(ClaimTypes.Email)?.Value ?? "unknown";
            var roleClaim = User.FindFirst(ClaimTypes.Role)?.Value ?? "unknown";

            _logger.LogInformation("Access granted to {Endpoint} by user {UserId} ({Email}) with role {Role}", endpointName, userIdClaim, emailClaim, roleClaim);
        }

        private void LogAccessDenied(string endpointName, string reason)
        {
            var userIdClaim = User.FindFirst("userId")?.Value ?? "unknown";
            var emailClaim = User.FindFirst(ClaimTypes.Name)?.Value ?? User.FindFirst(ClaimTypes.Email)?.Value ?? "unknown";
            var roleClaim = User.FindFirst(ClaimTypes.Role)?.Value ?? "unknown";

            _logger.LogWarning("Access denied to {Endpoint} for user {UserId} ({Email}) with role {Role}: {Reason}", endpointName, userIdClaim, emailClaim, roleClaim, reason);
        }

        // -------------------------
        // CRUD Endpoints
        // -------------------------
        [Authorize(Roles = "Admin")]
        [HttpGet]
        public async Task<ActionResult<IEnumerable<User>>> GetUsers()
        {
            LogAccess(nameof(GetUsers));
            return await _context.Users.ToListAsync();
        }

        [Authorize]
        [HttpGet("{id}")]
        public async Task<ActionResult<User>> GetUser(int id)
        {
            if (!IsSelfOrAdmin(id))
            {
                LogAccessDenied(nameof(GetUser), "user does not have access to the requested profile");
                return Forbid();
            }

            LogAccess(nameof(GetUser));
            var user = await _context.Users.FindAsync(id);
            if (user == null) return NotFound();
            return user;
        }

        [HttpPost]
        public async Task<ActionResult<User>> CreateUser(User user)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            var hasher = new PasswordHasher<User>();
            user.PasswordHash = hasher.HashPassword(user, user.Password);

            _context.Users.Add(user);
            await _context.SaveChangesAsync();
            return CreatedAtAction(nameof(GetUser), new { id = user.UserId }, user);
        }

        [Authorize]
        [HttpPut("{id}")]
        public async Task<IActionResult> UpdateUser(int id, User user)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            if (id != user.UserId) return BadRequest();

            if (!IsSelfOrAdmin(id))
            {
                LogAccessDenied(nameof(UpdateUser), "user is not allowed to update the requested profile");
                return Forbid();
            }

            LogAccess(nameof(UpdateUser));
            _context.Entry(user).State = EntityState.Modified;
            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                if (!_context.Users.Any(e => e.UserId == id))
                    return NotFound();
                else throw;
            }
            return NoContent();
        }

        [Authorize]
        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteUser(int id)
        {
            if (!IsSelfOrAdmin(id))
            {
                LogAccessDenied(nameof(DeleteUser), "user is not allowed to delete the requested profile");
                return Forbid();
            }

            LogAccess(nameof(DeleteUser));
            var user = await _context.Users.FindAsync(id);
            if (user == null) return NotFound();

            _context.Users.Remove(user);
            await _context.SaveChangesAsync();
            return NoContent();
        }

        // -------------------------
        // Auth Endpoints
        // -------------------------

        [HttpPost("register")]
        public async Task<IActionResult> Register(RegisterRequest request)   //from UserService, receiving parameter :  newUser (UserName, Email, Phone and Password) to this endpoint for registration
        {
            if (!ModelState.IsValid)            // ✅ Server-side validation
                return BadRequest(ModelState);

            var normalizedEmail = request.Email.Trim().ToLowerInvariant();
            var existingUser = await _context.Users.AnyAsync(u => u.Email.ToLower() == normalizedEmail);
            if (existingUser)
                return Conflict("Email already registered");

            var user = new User
                {
                    Email = request.Email,
                    UserName = request.UserName,
                    Role = "Customer"
                };

            _logger.LogInformation("Registration attempt for user {UserName} ({Email})", request.UserName, request.Email);

            user.PasswordHash = _hasher.HashPassword(user, request.Password);

            // Default role assignment
            user.Role = "Customer";

            _context.Users.Add(user);
            await _context.SaveChangesAsync();  // Save new user to database
            _logger.LogInformation("Registration succeeded for user {UserName} ({Email})", user.UserName, user.Email);
            
            UserRegisteredEvent evt = new UserRegisteredEvent
                {
                    UserName = request.UserName,
                    Email = request.Email
                };
            await _publisher.PublishAsync(evt);

            return Ok("User registered successfully");  // Return the created user (with UserId) if registration is successful
           
        }

        [HttpPost("login")]
        public async Task<IActionResult> Login([FromBody] LoginRequest request)
        {
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Email == request.Email);
            if (user == null)
            {
                _logger.LogWarning("Login failed: no user found for {Email}", request.Email);
                return Unauthorized("Invalid credentials");
            }

            _logger.LogInformation("Login attempt for {Email}", request.Email);

            var result = _hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);

            Console.WriteLine($"Verification result: {result}");

            if (result == PasswordVerificationResult.Failed)
            {
                _logger.LogWarning("Login failed: invalid password for {Email}", request.Email);
                return Unauthorized("Invalid credentials");
            }

            var role = string.IsNullOrEmpty(user.Role) ? "User" : user.Role;

            //Payload for JWT - include email, userId and role claims
            var claims = new[]
            {
                new Claim(JwtRegisteredClaimNames.Sub, user.Email ?? string.Empty),
                new Claim("userId", user.UserId.ToString()),
                new Claim(ClaimTypes.Role, role),
                new Claim(ClaimTypes.Name, user.UserName ?? user.Email ?? string.Empty) // ✅ Username for display
            };

            //Get the JWTKey, Issuer and audience from appsettings.json
            var jwtKey = _config["Jwt:Key"] ?? throw new Exception("Jwt:Key missing in appsettings.json");
            var jwtIssuer = _config["Jwt:Issuer"] ?? throw new Exception("Jwt:Issuer missing in appsettings.json");
            var jwtAudience = _config["Jwt:Audience"] ?? throw new Exception("Jwt:Audience missing in appsettings.json");

            // Create symmetric security key from the JWTKey defined in appsettings.json. This key will be used to sign the JWT token and should be kept
            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey));
            
            // Sign the token with the key and specify the algorithm
            var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

            // Create the JWT token (header, payload, signature) with claims, issuer, audience, expiry and signing credentials
            var jwtToken = new JwtSecurityToken(
                issuer: jwtIssuer,
                audience: jwtAudience,
                claims: claims,
                expires: DateTime.Now.AddMinutes(30),
                signingCredentials: creds);

            // Encode JWT token (header, payload, and signature) then serialize the JWT token to a string to send to client. This token will be stored in localstorage on client side and sent in Authorization header for subsequent requests
            var jwtString = new JwtSecurityTokenHandler().WriteToken(jwtToken);

            var refreshToken = Guid.NewGuid().ToString();
            var refreshExpiry = DateTime.Now.AddDays(7);

            var userToken = new RefreshToken
            {
                Token = refreshToken,
                Expires = refreshExpiry,
                UserId = user.UserId
            };
            _context.RefreshTokens.Add(userToken);
            await _context.SaveChangesAsync();  // save RefreshToken to database

            _logger.LogInformation("Login succeeded for {Email} with role {Role}", user.Email, role);
            return Ok(new LoginResponse     // send both JwtToken and RefreshToken to Login.razor after successful login. Client will store them in localstorage and use them for subsequent requests and token refresh.
            {
                JwtToken = jwtString,       // this JwtToken containes claims (email, userId and role), issuer, audience, expires, signingCredentials and is signed with the key defined in appsettings.json. This token is sent to client and stored in localstorage with key "jwt".
                RefreshToken = refreshToken // RefreshToken containes Token, Expires and UserId
            }); 
        }

        [HttpPost("refresh")]
        public async Task<IActionResult> Refresh([FromBody] RefreshRequest request)
        {
            var storedToken = await _context.RefreshTokens
                .FirstOrDefaultAsync(t => t.Token == request.RefreshToken);

            if (storedToken == null || storedToken.Expires < DateTime.Now)
                return Unauthorized("Invalid or expired refresh token");

            var user = await _context.Users.FindAsync(storedToken.UserId);
            if (user == null) return Unauthorized("User not found");

            var claims = new[]
            {
                new Claim(JwtRegisteredClaimNames.Sub, user.Email),
                new Claim("userId", user.UserId.ToString()),
                new Claim(ClaimTypes.Role, user.Role)
            };

            var jwtKey = _config["Jwt:Key"];
            if (string.IsNullOrEmpty(jwtKey))
            {
                throw new InvalidOperationException("JWT Key is missing in configuration.");
            }

            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey));
            var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

            var newJwt = new JwtSecurityToken(
                issuer: _config["Jwt:Issuer"],
                audience: _config["Jwt:Audience"],
                claims: claims,
                expires: DateTime.Now.AddMinutes(30),
                signingCredentials: creds);

            var jwtString = new JwtSecurityTokenHandler().WriteToken(newJwt);

            return Ok(new JwtResponse
            {
                JwtToken = jwtString
            });
        }

        // -------------------------
        // Role Management Endpoint
        // -------------------------

        [Authorize(Roles = "Admin")]
        [HttpPut("promote/{id}")]
        public async Task<IActionResult> PromoteToAdmin(int id)
        {
            var user = await _context.Users.FindAsync(id);
            if (user == null) return NotFound();

            user.Role = "Admin";
            await _context.SaveChangesAsync();
            return Ok(user);
        }
    }

    

}
