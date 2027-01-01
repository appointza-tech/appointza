import Header from "@/components/layout/Header";
import Footer from "@/components/layout/Footer";
import { Seo } from "@/components/Seo";

const Terms = () => {
  return (
    <div className="min-h-screen bg-gray-50">
      <Seo
        title="Terms of Service"
        description="Terms of Service for Appointza appointment, event, and stay booking."
        canonical="https://appointza.com/terms"
      />

      <Header />

      <main className="pt-24 pb-16 px-4">
        <div className="container mx-auto max-w-4xl">
          <div className="bg-white rounded-lg shadow-lg p-8">
            <h1 className="text-3xl font-bold text-appointza-navy mb-2">Terms of Service</h1>
            <p className="text-gray-600 mb-8">
              Effective Date: 1 January 2027 | Last Updated: 1 January 2027
            </p>

            <div className="space-y-8 text-gray-700 leading-relaxed">
              <section>
                <p>
                  These Terms of Service (“Terms”) govern access to and use of the websites, apps,
                  organisation booking sites, and related services offered by Appointza Technology
                  (OPC) Private Limited (“Appointza”, “we”, “our”, or “us”). By creating an account
                  or using the Services, you agree to these Terms and our Privacy Policy.
                </p>
                <p className="mt-4 rounded-md border border-amber-200 bg-amber-50 p-3 text-sm text-amber-950">
                  Owner review: confirm the grievance contact placeholders in section 16 and any
                  commercial terms for paid plans before publishing.
                </p>
              </section>

              <section>
                <h2 className="text-2xl font-semibold text-appointza-navy mb-4">1. The Services</h2>
                <p>
                  Appointza provides software for Indian businesses to publish a booking website and
                  manage appointments, events, and room stays. Customers can discover businesses and
                  request bookings. Appointza is a technology platform. The business you book with
                  is responsible for the underlying service, event, or stay.
                </p>
              </section>

              <section>
                <h2 className="text-2xl font-semibold text-appointza-navy mb-4">2. Eligibility and accounts</h2>
                <ul className="list-disc list-inside space-y-2">
                  <li>You must be at least 18 years old and able to enter a binding contract in India.</li>
                  <li>You must provide accurate registration and booking information.</li>
                  <li>You are responsible for activity under your account and for keeping login access secure.</li>
                  <li>Organisation owners control staff access through Owner / Staff permission flags.</li>
                </ul>
              </section>

              <section>
                <h2 className="text-2xl font-semibold text-appointza-navy mb-4">3. Bookings</h2>
                <ul className="list-disc list-inside space-y-2">
                  <li>A booking is confirmed only when the platform shows it as confirmed or the business accepts it.</li>
                  <li>Past dates and unavailable slots cannot be booked.</li>
                  <li>Cancellation, refund, reschedule, check-in, and no-show rules are set by the business, unless a payment law requires otherwise.</li>
                  <li>Customers should arrive on time and follow the business’s venue rules.</li>
                </ul>
              </section>

              <section>
                <h2 className="text-2xl font-semibold text-appointza-navy mb-4">4. Payments via Razorpay</h2>
                <p>
                  Where a business or Appointza enables online payment, checkout is processed by
                  Razorpay in Indian Rupees (INR). Card, UPI, and wallet credentials are entered on
                  Razorpay’s systems. Appointza stores payment status and references, not full card
                  data. Failed, delayed, or reversed payments may leave a booking unpaid or
                  unconfirmed. Chargebacks and bank disputes are handled under Razorpay and bank
                  rules, together with the business’s cancellation policy.
                </p>
                <p className="mt-4">
                  Organisation subscriptions and booking-credit recharges are fees paid to Appointza.
                  Customer booking payments, where collected online, are for the business’s service
                  unless the checkout page says otherwise.
                </p>
              </section>

              <section>
                <h2 className="text-2xl font-semibold text-appointza-navy mb-4">5. WhatsApp, SMS, and email</h2>
                <p>
                  We may send OTPs and transactional messages about bookings, payments, and account
                  security by WhatsApp, SMS, email, or push notification. Businesses may send
                  service messages to their own customers through Appointza. Marketing messages
                  require the consent or opt-in rules that apply to that channel. Message delivery
                  depends on the mobile network and the third-party provider.
                </p>
              </section>

              <section>
                <h2 className="text-2xl font-semibold text-appointza-navy mb-4">6. Business responsibilities</h2>
                <ul className="list-disc list-inside space-y-2">
                  <li>Businesses must list accurate prices in INR, availability, taxes, and policies.</li>
                  <li>Businesses must honour confirmed bookings or promptly inform the customer of a change.</li>
                  <li>Businesses are responsible for customer data they collect through Appointza and for using staff permissions correctly.</li>
                  <li>Businesses must not upload unlawful, misleading, or infringing content.</li>
                </ul>
              </section>

              <section>
                <h2 className="text-2xl font-semibold text-appointza-navy mb-4">7. Acceptable use</h2>
                <p>You must not:</p>
                <ul className="list-disc list-inside space-y-2 mt-2">
                  <li>Use the Services for unlawful, fraudulent, or abusive activity.</li>
                  <li>Attempt to access another organisation’s data or bypass security.</li>
                  <li>Scrape, overload, or reverse engineer the platform except as allowed by law.</li>
                  <li>Send spam or messages without a lawful basis.</li>
                </ul>
              </section>

              <section>
                <h2 className="text-2xl font-semibold text-appointza-navy mb-4">8. Intellectual property</h2>
                <p>
                  Appointza software, branding, and site design belong to Appointza Technology (OPC)
                  Private Limited. Businesses keep ownership of their own logos, photos, and listing
                  content, and grant Appointza a licence to host and display that content to operate
                  the Services.
                </p>
              </section>

              <section>
                <h2 className="text-2xl font-semibold text-appointza-navy mb-4">9. Privacy</h2>
                <p>
                  Our collection and use of personal data is described in the{" "}
                  <a href="/privacy" className="font-medium text-appointza-teal underline">
                    Privacy Policy
                  </a>
                  . You can request account deletion at{" "}
                  <a href="/delete-account" className="font-medium text-appointza-teal underline">
                    appointza.com/delete-account
                  </a>
                  .
                </p>
              </section>

              <section>
                <h2 className="text-2xl font-semibold text-appointza-navy mb-4">10. Suspension and termination</h2>
                <p>
                  We may suspend or close an account that violates these Terms, creates security
                  risk, or is required to be restricted by law. You may stop using the Services and
                  delete your account at any time. Provisions that should survive, including payment
                  obligations, liability limits, and governing law, continue after termination.
                </p>
              </section>

              <section>
                <h2 className="text-2xl font-semibold text-appointza-navy mb-4">11. Disclaimers</h2>
                <p>
                  The Services are provided on an “as available” basis. We do not guarantee
                  uninterrupted access, a particular search ranking, or the quality of a business’s
                  service, event, or stay. Public listings may exclude test or demo records.
                </p>
              </section>

              <section>
                <h2 className="text-2xl font-semibold text-appointza-navy mb-4">12. Limitation of liability</h2>
                <p>
                  To the maximum extent permitted by Indian law, Appointza is not liable for
                  indirect or consequential loss, loss of profit, or disputes between a customer and
                  a business. Our aggregate liability arising out of the Services is limited to the
                  fees you paid to Appointza for the Services in the three months before the claim,
                  or INR 1,000, whichever is higher. Nothing in these Terms limits liability that
                  cannot be limited under Indian law.
                </p>
              </section>

              <section>
                <h2 className="text-2xl font-semibold text-appointza-navy mb-4">13. Indemnity</h2>
                <p>
                  You will indemnify Appointza against claims arising from your content, your
                  bookings, your breach of these Terms, or your violation of law, except to the
                  extent caused by Appointza’s wilful misconduct.
                </p>
              </section>

              <section>
                <h2 className="text-2xl font-semibold text-appointza-navy mb-4">14. Changes</h2>
                <p>
                  We may update these Terms by posting a revised version on this page. Continued use
                  after the “Last Updated” date means you accept the revised Terms.
                </p>
              </section>

              <section>
                <h2 className="text-2xl font-semibold text-appointza-navy mb-4">15. Governing law</h2>
                <p>
                  These Terms are governed by the laws of India. Courts at Cuddalore, Tamil Nadu,
                  India have exclusive jurisdiction, subject to any non-waivable consumer forum
                  rights.
                </p>
              </section>

              <section>
                <h2 className="text-2xl font-semibold text-appointza-navy mb-4">16. Contact</h2>
                <p>
                  <strong>APPOINTZA TECHNOLOGY (OPC) PRIVATE LIMITED</strong>
                  <br />
                  83A/7, Cuddalore Main Road, Opp. Aiswariya Home Needs, 2nd Floor, Panruti,
                  Cuddalore 607106, Tamil Nadu, India
                  <br />
                  Email: appointza@gmail.com
                  <br />
                  Phone: +91-9080539126
                </p>
                <p className="mt-4 rounded-md border border-amber-200 bg-amber-50 p-3 text-sm text-amber-950">
                  [PLACEHOLDER — owner to confirm] Grievance Officer name: _______________________
                  <br />
                  [PLACEHOLDER — owner to confirm] Grievance Officer email: _______________________
                </p>
              </section>
            </div>
          </div>
        </div>
      </main>

      <Footer />
    </div>
  );
};

export default Terms;
