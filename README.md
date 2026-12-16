**Power7 - E-Commerce Store ⚡**

Power7 is an online store specializing in premium energy-boosting products: energy drinks, pre-workout supplements, specialty coffee, and natural vitamin juices. Built for young adults and athletes, focusing on a clean UI, fast checkout, and mobile-first experience.

**👥 Team**

**Ponoran Claudiu Mihai** - Storefront & User Management (A1, A2, A4, A8, A11, A12)

**Oprea Iulian Marian** - Purchase Flow, Payment & Administration (A3, A5, A6, A7, A9, A10)

**Bonuses** - B1 (Filtered Search) + B6 (Transactional Email)


**🛠️ Technology Stack**

**Frontend**: HTML5, CSS, Bootstrap 5, JavaScript
**Backend**: C# in .NET 10 
**Database**: SQLite / PostgreSQL (via Entity Framework Core)
**Payments**: Stripe (Test Mode)
**Environment & Tests**: Docker Compose, xUnit

1. Copy `.env.example` to `.env` (or configure `appsettings.Development.json`) with your Stripe test keys and Mailtrap credentials

2. Start the application - the store will be available at http://localhost:8080
    dotnet run --project Power7 
    or
    docker compose up -d --build 

2. Running tests 
    docker compose exec app dotnet test

3. Stripe webhooks locally
stripe listen --events checkout.session.completed,checkout.session.expired --forward-to https://localhost:7159/api/webhook/stripe --skip-verify

**AI TOOLS USAGE DECLARATION** - 
    Claude/Gemini - used to help at the presentations (correct spelling and some ideas), sometimes used in coding (giving ideas, debugging) 
