using RestSharp;
using RestSharp.Authenticators;
using StorySpoilerRegularExam.DTOs;
using System.Net;
using System.Text.Json;
using System.Linq;

namespace StorySpoilerRegularExam

{
    public class Tests
    {
        private const string BaseUrl = "http://144.91.123.158:100";
        private const string Username = "test1112223";
        private const string Password = "test111";

        private static RestClient client = null;
        private static string? lastCreatedStoryId;

        private static string? FindId(JsonElement element)
        {
            if (element.ValueKind != JsonValueKind.Object) return null;
            foreach (var property in from property in element.EnumerateObject()
                                     where property.Name.Equals("storyId", StringComparison.OrdinalIgnoreCase) ||
                                property.Name.Equals("id", StringComparison.OrdinalIgnoreCase)
                                     select property)
            {
                return property.Value.ToString();
            }

            return null;
        }


        [OneTimeSetUp]
        public async Task Authenticate()
        {
            var loginClient = new RestClient(BaseUrl);
            var loginRequest = new RestRequest("/api/User/Authentication", Method.Post);
            loginRequest.AddJsonBody(new
            {
                userName = Username,
                password = Password,
            });
            RestResponse loginResponse = await loginClient.ExecuteAsync(loginRequest);

            Assert.That(loginResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK), $"Authentication failed. Status: {loginResponse.StatusCode}, Response: {loginResponse.Content}");
            Assert.That(loginResponse.Content, Is.Not.Null.And.Not.Empty, "Authentication response data is not null or empty");

            using JsonDocument document = JsonDocument.Parse(loginResponse.Content);
            string token = document.RootElement.GetProperty("accessToken").GetString();

            Assert.That(token, Is.Not.Null.And.Not.Empty, "Access token is not null or empty");


            client = new RestClient(new RestClientOptions(BaseUrl)
            {
                Authenticator = new JwtAuthenticator(token)
            });
        }
        [OneTimeTearDown]
        public void DisposeClient()
        {
            client?.Dispose();
        }


        [Test, Order(1)]
        public async Task CreateStory_WithRequiredFields_ShouldSucceed()
        {
            var request = new RestRequest("/api/Story/Create", Method.Post);
            request.AddJsonBody(new StoryDTO
            {
                Title = "Test story",
                Description = "Story created by an automated test.",
                Url = ""
            });

            RestResponse response = await client.ExecuteAsync(request);

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created), response.Content);
            Assert.That(response.Content, Is.Not.Null.And.Not.Empty);

            using JsonDocument document = JsonDocument.Parse(response.Content!);
            Assert.That(document.RootElement.GetProperty("msg").GetString(), Is.EqualTo("Successfully created!"));

            lastCreatedStoryId = FindId(document.RootElement);

            // Fallback: look the story up in the full list by its title
            if (string.IsNullOrEmpty(lastCreatedStoryId))
            {
                var allRequest = new RestRequest("/api/Story/All", Method.Get);
                RestResponse allResponse = await client.ExecuteAsync(allRequest);

                using JsonDocument all = JsonDocument.Parse(allResponse.Content!);
                foreach (var story in all.RootElement.EnumerateArray())
                {
                    if (story.TryGetProperty("title", out var title) && title.GetString() == "Test story")
                    {
                        lastCreatedStoryId = FindId(story);
                    }
                }
            }

            Assert.That(lastCreatedStoryId, Is.Not.Null.And.Not.Empty,
                "Could not find the story ID. Create response: " + response.Content);
        }

        [Test, Order(2)]
        public async Task EditLastCreatedStory_ShouldSucceed()
        {
            Assert.That(lastCreatedStoryId, Is.Not.Null.And.Not.Empty, "No story ID from test 1");

            var request = new RestRequest("/api/Story/Edit/{storyId}", Method.Put);
            request.AddUrlSegment("storyId", lastCreatedStoryId!);
            request.AddJsonBody(new StoryDTO
            {
                Title = "Edited test story",
                Description = "Story edited by an automated test.",
                Url = ""
            });

            RestResponse<ApiResponseDTO> response = await client.ExecuteAsync<ApiResponseDTO>(request);

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK),
                $"URL: {response.ResponseUri} | Body: {response.Content}");
            Assert.That(response.Data!.Msg, Is.EqualTo("Successfully edited"));
        }

        [Test, Order(3)]
        public async Task GetAllStories_ShouldReturnNonEmptyArray()
        {
            var request = new RestRequest("/api/Story/All", Method.Get);

            RestResponse response = await client.ExecuteAsync(request);

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), response.Content);
            Assert.That(response.Content, Is.Not.Null.And.Not.Empty);

            using JsonDocument document = JsonDocument.Parse(response.Content!);
            JsonElement stories = document.RootElement;

            Assert.That(stories.ValueKind, Is.EqualTo(JsonValueKind.Array));
            Assert.That(stories.GetArrayLength(), Is.GreaterThan(0));
        }

        [Test, Order(4)]
        public async Task DeleteEditedStory_ShouldSucceed()
        {
            Assert.That(lastCreatedStoryId, Is.Not.Null.And.Not.Empty, "No story ID from test 1");

            var request = new RestRequest("/api/Story/Delete/{storyId}", Method.Delete);
            request.AddUrlSegment("storyId", lastCreatedStoryId!);

            RestResponse response = await client.ExecuteAsync(request);

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK),
                $"URL: {response.ResponseUri} | Body: {response.Content}");
            Assert.That(response.Content, Does.Contain("Deleted successfully!"));
        }

        [Test, Order(5)]
        public async Task CreateStory_WithoutRequiredFields_ShouldReturnBadRequest()
        {
            var request = new RestRequest("/api/Story/Create", Method.Post);
            request.AddJsonBody(new StoryDTO
            {
                Title = "",
                Description = "",
                Url = ""
            });

            RestResponse response = await client.ExecuteAsync(request);

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), response.Content);
        }

        [Test, Order(6)]
        public async Task EditNonExistingStory_ShouldReturnBadRequest()
        {
            var request = new RestRequest("/api/Story/Edit/{storyId}", Method.Put);
            request.AddUrlSegment("storyId", "112233");
            request.AddJsonBody(new StoryDTO
            {
                Title = "Edited non-existing story",
                Description = "This story does not exist.",
                Url = ""
            });

            RestResponse response = await client.ExecuteAsync(request);

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound), response.Content);
            Assert.That(response.Content, Does.Contain("No spoilers..."));
        }

        [Test, Order(7)]
        public async Task DeleteNonExistingStory_ShouldReturnBadRequest()
        {
            var request = new RestRequest("/api/Story/Delete/{storyId}", Method.Delete);
            request.AddUrlSegment("storyId", "112233");

            RestResponse response = await client.ExecuteAsync(request);

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest),
                $"URL: {response.ResponseUri} | Body: {response.Content}");
            Assert.That(response.Content, Does.Contain("Unable to delete this story spoiler!"));
        }
    }
}
