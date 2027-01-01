import Header from "@/components/layout/Header";
import Footer from "@/components/layout/Footer";
import { Seo } from "@/components/Seo";

const Privacy = () => {
  return (
    <div className="min-h-screen bg-gray-50">
      <Seo
        title="Privacy Policy"
        description="How Appointza Technology (OPC) Private Limited collects, uses, and protects personal data."
        canonical="https://appointza.com/privacy"
      />

      <Header />

      <main className="pt-24 pb-16 px-4">
        <div className="container mx-auto max-w-4xl">
          <div className="bg-white rounded-lg shadow-lg p-8">
            <h1 className="text-3xl font-bold text-appointza-navy mb-2">Privacy Policy</h1>
            <p className="text-gray-600 mb-8">
              Effective Date: 1 January 2027 | Last Updated: 1 January 2027
            </p>

            <div className="space-y-8 text-gray-700 leading-relaxed">
              <section>
                <p>
                  This Privacy Policy explains how Appointza Technology (OPC) Private Limited
                  (“Appointza”, “we”, “our”, or “us”) collects, uses, shares, and protects personal
                  data when businesses and customers use https://appointza.com, our Android/iOS apps,
                  organisation booking websites, and related services (together, the “Services”).
                </p>
                <p className="mt-4">
                  Appointza is an appointment, event, and room-stay booking platform for businesses in
                  India. We process personal data in accordance with the Digital Personal Data
                  Protection Act, 2023, the Information Technology Act, 2000, and other applicable
                  Indian law.
                </p>
                <p className="mt-4 rounded-md border border-amber-200 bg-amber-50 p-3 text-sm text-amber-950">
                  Owner review: confirm the grievance officer name, email, and postal address in
                  section 14 before publishing. Those fields are marked as placeholders.
                </p>
              </section>

              <section>
                <h2 className="text-2xl font-semibold text-appointza-navy mb-4">1. Who this policy covers</h2>
                <ul className="list-disc list-inside space-y-2">
                  <li>Customers who browse, book, pay, or manage appointments, events, or stays.</li>
                  <li>Organisation owners and staff who run a business on Appointza.</li>
                  <li>Visitors to Appointza marketing pages and public organisation websites.</li>
                </ul>
              </section>

              <section>
                <h2 className="text-2xl font-semibold text-appointza-navy mb-4">2. Data we collect</h2>
                <h3 className="text-lg font-medium text-gray-900 mb-2">Account and contact data</h3>
                <p>
                  Name, mobile number, email address, login credentials or OTP verification records,
                  profile photo, and organisation or staff role.
                </p>
                <h3 className="text-lg font-medium text-gray-900 mb-2 mt-4">Booking and business data</h3>
                <p>
                  Service, event, and room booking details; dates and slots; guest counts; notes;
                  invoices; loyalty activity; and support messages.
                </p>
                <h3 className="text-lg font-medium text-gray-900 mb-2 mt-4">Customer data of businesses</h3>
                <p>
                  When a business uses Appointza, it may store its own customer records, enquiry
                  details, visit history, and communication preferences. For that customer data the
                  business is the data fiduciary / controller, and Appointza processes the data on
                  the business’s instructions to provide the Services.
                </p>
                <h3 className="text-lg font-medium text-gray-900 mb-2 mt-4">Payment data</h3>
                <p>
                  Online payments are processed by Razorpay. Appointza receives payment status,
                  amount, currency (INR), and Razorpay payment or order identifiers. We do not store
                  full card numbers, CVV, UPI PIN, or net-banking passwords.
                </p>
                <h3 className="text-lg font-medium text-gray-900 mb-2 mt-4">Messages</h3>
                <p>
                  We send transactional WhatsApp, SMS, email, and push messages such as OTPs, booking
                  confirmations, reminders, and cancellation notices. If a business enables campaigns,
                  we process the audience list and delivery status needed to send those messages.
                </p>
                <h3 className="text-lg font-medium text-gray-900 mb-2 mt-4">Device, cookie, and analytics data</h3>
                <p>
                  IP address, browser or device type, pages viewed, referring URL, and approximate
                  location derived from IP. We use cookies and similar technologies for login,
                  security, preferences, and analytics.
                </p>
              </section>

              <section>
                <h2 className="text-2xl font-semibold text-appointza-navy mb-4">3. Why we use personal data</h2>
                <ul className="list-disc list-inside space-y-2">
                  <li>To create and secure accounts, and to verify mobile numbers.</li>
                  <li>To show availability and complete appointments, events, and stays.</li>
                  <li>To process payments, refunds, credits, and subscription billing.</li>
                  <li>To send transactional WhatsApp, SMS, email, and push notifications.</li>
                  <li>To provide dashboards, reports, CRM, and staff access for the organisation.</li>
                  <li>To prevent fraud, abuse, and security incidents.</li>
                  <li>To measure product usage and improve the Services.</li>
                  <li>To comply with law, tax, accounting, and lawful requests.</li>
                </ul>
              </section>

              <section>
                <h2 className="text-2xl font-semibold text-appointza-navy mb-4">4. Legal bases</h2>
                <p>
                  We process personal data with consent where required, to perform a contract or
                  booking, to comply with law, and for legitimate uses permitted under Indian law,
                  such as securing the platform and preventing fraud.
                </p>
              </section>

              <section>
                <h2 className="text-2xl font-semibold text-appointza-navy mb-4">5. How we share data</h2>
                <ul className="list-disc list-inside space-y-2">
                  <li>With the business you book with, so they can fulfil the appointment, event, or stay.</li>
                  <li>With Razorpay and banks or UPI apps involved in a payment you start.</li>
                  <li>With WhatsApp/Meta, SMS, email, Firebase, and push providers that deliver messages.</li>
                  <li>With analytics providers such as Google Analytics and Microsoft Clarity, where enabled.</li>
                  <li>With hosting, storage, and infrastructure providers that operate the Services.</li>
                  <li>When required by law, court order, or to protect rights, safety, and security.</li>
                  <li>In a merger, financing, or sale of assets, subject to this policy.</li>
                </ul>
                <p className="mt-4">We do not sell personal data.</p>
              </section>

              <section>
                <h2 className="text-2xl font-semibold text-appointza-navy mb-4">6. Cookies and analytics</h2>
                <p>
                  Essential cookies keep you signed in and protect forms. Analytics cookies and
                  similar tools help us understand which pages are used. Marketing tags, including
                  Google Ads conversion tags, fire only after a real completed action such as a
                  successful registration. You can control cookies in your browser. Blocking some
                  cookies may limit login or booking features.
                </p>
              </section>

              <section>
                <h2 className="text-2xl font-semibold text-appointza-navy mb-4">7. Retention</h2>
                <p>
                  We keep account and booking records for as long as the account is active and as
                  needed to provide the Services, resolve disputes, prevent fraud, and meet tax or
                  legal retention duties. Payment references are kept for reconciliation. Message
                  delivery logs are kept for a limited operational period. When data is no longer
                  required, we delete or anonymise it, unless law requires a longer hold.
                </p>
              </section>

              <section>
                <h2 className="text-2xl font-semibold text-appointza-navy mb-4">8. Security</h2>
                <p>
                  We use HTTPS, access controls, and role checks for owner, staff, and customer
                  screens. Staff access is limited by the organisation’s permission flags. No method
                  of transmission or storage is completely secure, and we will notify affected users
                  and authorities where Indian law requires it.
                </p>
              </section>

              <section>
                <h2 className="text-2xl font-semibold text-appointza-navy mb-4">9. Your rights</h2>
                <p>Subject to Indian law, you may request to:</p>
                <ul className="list-disc list-inside space-y-2 mt-2">
                  <li>Access a summary of personal data we hold about you.</li>
                  <li>Correct inaccurate or incomplete data.</li>
                  <li>Withdraw consent for optional processing, such as marketing messages.</li>
                  <li>Delete your account and associated personal data, subject to legal retention.</li>
                  <li>Nominate another person to exercise rights in the event of death or incapacity.</li>
                  <li>Raise a grievance about our handling of your data.</li>
                </ul>
                <p className="mt-4">
                  To delete your Appointza account, visit{" "}
                  <a href="https://appointza.com/delete-account" className="font-medium text-appointza-teal underline">
                    appointza.com/delete-account
                  </a>
                  . If a business holds your booking record, you may also contact that business.
                </p>
              </section>

              <section>
                <h2 className="text-2xl font-semibold text-appointza-navy mb-4">10. Children</h2>
                <p>
                  The Services are intended for users aged 18 or older. We do not knowingly collect
                  personal data from children. If you believe a child has provided data, contact us
                  and we will delete it where required.
                </p>
              </section>

              <section>
                <h2 className="text-2xl font-semibold text-appointza-navy mb-4">11. Cross-border processing</h2>
                <p>
                  Some processors, such as cloud, analytics, or messaging providers, may process data
                  outside India. Where that happens, we use providers that offer contractual and
                  security safeguards appropriate to the data.
                </p>
              </section>

              <section>
                <h2 className="text-2xl font-semibold text-appointza-navy mb-4">12. Changes</h2>
                <p>
                  We may update this policy. The “Last Updated” date will change when we do. Material
                  changes will be posted on this page.
                </p>
              </section>

              <section>
                <h2 className="text-2xl font-semibold text-appointza-navy mb-4">
                  13. Napz Destination Alarm (com.wakemethere)
                </h2>
                <p>
                  Napz is a separate destination arrival-alarm app published by Appointza Technology
                  (OPC) Private Limited. Precise trip location used for arrival alarms is processed
                  on the device. Map search may send the query and coordinates to Google Maps,
                  Places, Geocoding, or OpenStreetMap Nominatim. Napz account deletion is available
                  in the Napz Account screen or by emailing appointza@gmail.com with the subject
                  “Napz Account Deletion”.
                </p>
              </section>

              <section>
                <h2 className="text-2xl font-semibold text-appointza-navy mb-4">14. Grievance contact</h2>
                <p>
                  For privacy questions, access or deletion requests, or complaints, contact:
                </p>
                <p className="mt-4">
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
                  <br />
                  We will acknowledge grievances and respond within the timelines required by Indian
                  law.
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

export default Privacy;
